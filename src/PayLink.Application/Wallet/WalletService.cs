using PayLink.Application.Audit;
using PayLink.Domain.Common;
using PayLink.Domain.Wallets;

namespace PayLink.Application.Wallets;

public class WalletService : IWalletService
{
    private const int MaxAttempts = 5;

    private readonly IWalletRepository _wallets;
    private readonly IAuditLog? _audit;

    // The audit log is optional so tests that don't care about auditing stay unchanged.
    public WalletService(IWalletRepository wallets, IAuditLog? audit = null)
    {
        _wallets = wallets;
        _audit = audit;
    }

    public async Task<WalletBalance?> GetBalanceAsync(long walletId, CancellationToken ct = default)
    {
        var wallet = await _wallets.GetAsync(walletId);

        if (wallet is null)
            return null;

        return new WalletBalance(wallet.WalletId, wallet.AvailableBalance, wallet.HeldBalance);
    }

    // Each money operation retries when another request changed the same wallet first (hard case #4).
    // Each successful money movement also writes an audit entry (US-25, NFR-05).
    public async Task<WalletOperationResult> HoldFundsAsync(HoldRequest request, CancellationToken ct = default)
    {
        var result = await WithRetryAsync(() => HoldOnceAsync(request, ct));
        Audit(result, request.ActorUserId, "Hold", request.WalletId, request.PaymentReference,
            $"Hold {request.Total} for payment");
        return result;
    }

    public async Task<WalletOperationResult> SettleHoldAsync(SettleRequest request, CancellationToken ct = default)
    {
        var result = await WithRetryAsync(() => SettleOnceAsync(request, ct));
        Audit(result, request.ActorUserId, "Capture", request.WalletId, request.PaymentReference,
            $"Capture {request.Total} on biller confirmation");

        if (!request.Fee.IsZero)
            Audit(result, request.ActorUserId, "FeeIncome", request.WalletId, request.PaymentReference,
                $"Fee {request.Fee} to the SYSTEM wallet");

        if (request.AgentWalletId is long agentWalletId && !request.AgentCommission.IsZero)
            Audit(result, request.ActorUserId, "AgentCommission", agentWalletId, request.PaymentReference,
                $"Commission {request.AgentCommission} from the SYSTEM wallet");

        return result;
    }

    public async Task<WalletOperationResult> ReleaseHoldAsync(ReleaseRequest request, CancellationToken ct = default)
    {
        var result = await WithRetryAsync(() => ReleaseOnceAsync(request, ct));
        Audit(result, request.ActorUserId, "Release", request.WalletId, request.PaymentReference, request.Reason);
        return result;
    }

    public async Task<WalletOperationResult> CreditAsync(CreditRequest request, CancellationToken ct = default)
    {
        var result = await WithRetryAsync(() => CreditOnceAsync(request, ct));
        Audit(result, request.ActorUserId, request.EntryType.ToString(), request.WalletId, request.Reference,
            request.Reason);
        return result;
    }

    // Writes one audit entry, but only when money actually moved (Succeeded, not AlreadyApplied).
    private void Audit(WalletOperationResult result, long actorUserId, string action, long walletId,
        string reference, string reason)
    {
        if (_audit is null || result.Status != WalletOperationStatus.Succeeded)
            return;

        var actor = actorUserId == 0 ? "system" : $"user:{actorUserId}";
        _audit.Write(new AuditEntry(DateTimeOffset.UtcNow, actor, action, $"wallet:{walletId} ref:{reference}", reason));
    }

    private async Task<WalletOperationResult> HoldOnceAsync(HoldRequest request, CancellationToken ct)
    {
        if (request.Total <= Money.Zero)
            return Rejected(WalletOperationStatus.InvalidAmount);

        var wallet = await _wallets.GetAsync(request.WalletId);

        if (wallet is null)
            return Rejected(WalletOperationStatus.WalletNotFound);

        if (wallet.HasEntry(LedgerEntryType.Hold, request.PaymentReference))
            return Rejected(WalletOperationStatus.AlreadyApplied);

        if (wallet.AvailableBalance < request.Total)
            return Rejected(WalletOperationStatus.InsufficientFunds);

        var rows = wallet.HoldFunds(request.Total, request.PaymentReference);

        await _wallets.SaveChangesAsync();

        return Succeeded(rows);
    }

    private async Task<WalletOperationResult> SettleOnceAsync(SettleRequest request, CancellationToken ct)
    {
        // 1. Check the amounts
        if (request.Total <= Money.Zero || request.Fee.IsNegative || request.AgentCommission.IsNegative)
            return Rejected(WalletOperationStatus.InvalidAmount);

        if (request.AgentCommission > request.Fee)
            return Rejected(WalletOperationStatus.InvalidAmount);

        if (request.AgentWalletId is null && !request.AgentCommission.IsZero)
            return Rejected(WalletOperationStatus.InvalidAmount);

        // 2. Check the customer's hold
        var customer = await _wallets.GetAsync(request.WalletId);

        if (customer is null)
            return Rejected(WalletOperationStatus.WalletNotFound);

        if (customer.HasEntry(LedgerEntryType.Capture, request.PaymentReference))
            return Rejected(WalletOperationStatus.AlreadyApplied);

        var held = customer.OpenHoldAmount(request.PaymentReference);

        if (held is null)
            return Rejected(WalletOperationStatus.HoldNotFound);

        if (held.Value != request.Total)
            return Rejected(WalletOperationStatus.InvalidAmount);

        // 3. Load every other wallet BEFORE changing anything
        var system = await _wallets.GetSystemWalletAsync()
            ?? throw new InvalidOperationException("SYSTEM wallet not found. Has the migration seed run?");

        Wallet? agent = null;

        if (request.AgentWalletId is long agentWalletId)
        {
            agent = await _wallets.GetAsync(agentWalletId);

            if (agent is null)
                return Rejected(WalletOperationStatus.WalletNotFound);
        }

        // 4. All checks passed: make every change, then save once
        var rows = new List<LedgerEntry>();

        rows.AddRange(customer.SettleHold(request.Total, request.PaymentReference));

        if (!request.Fee.IsZero)
            rows.AddRange(system.Credit(request.Fee, LedgerEntryType.FeeIncome, request.PaymentReference));

        if (agent is not null && !request.AgentCommission.IsZero)
        {
            rows.AddRange(agent.Credit(request.AgentCommission, LedgerEntryType.AgentCommission, request.PaymentReference));
            rows.AddRange(system.Debit(request.AgentCommission, LedgerEntryType.AgentCommission, request.PaymentReference));
        }

        await _wallets.SaveChangesAsync();

        return Succeeded(rows);
    }

    private async Task<WalletOperationResult> ReleaseOnceAsync(ReleaseRequest request, CancellationToken ct)
    {
        var wallet = await _wallets.GetAsync(request.WalletId);

        if (wallet is null)
            return Rejected(WalletOperationStatus.WalletNotFound);

        if (wallet.HasEntry(LedgerEntryType.Release, request.PaymentReference))
            return Rejected(WalletOperationStatus.AlreadyApplied);

        var held = wallet.OpenHoldAmount(request.PaymentReference);

        if (held is null)
            return Rejected(WalletOperationStatus.HoldNotFound);

        var rows = wallet.ReleaseHold(held.Value, request.PaymentReference);

        await _wallets.SaveChangesAsync();

        return Succeeded(rows);
    }

    private async Task<WalletOperationResult> CreditOnceAsync(CreditRequest request, CancellationToken ct)
    {
        if (request.Amount <= Money.Zero)
            return Rejected(WalletOperationStatus.InvalidAmount);

        var wallet = await _wallets.GetAsync(request.WalletId);

        if (wallet is null)
            return Rejected(WalletOperationStatus.WalletNotFound);

        if (wallet.HasEntry(request.EntryType, request.Reference))
            return Rejected(WalletOperationStatus.AlreadyApplied);

        var rows = wallet.Credit(request.Amount, request.EntryType, request.Reference);

        await _wallets.SaveChangesAsync();

        return Succeeded(rows);
    }

    private static async Task<WalletOperationResult> WithRetryAsync(Func<Task<WalletOperationResult>> operation)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await operation();
            }
            catch (WalletConcurrencyException) when (attempt < MaxAttempts)
            {
                // Another request changed the wallet first. The repository dropped our stale copy,
                // so the next attempt loads fresh data and checks the balance again.
            }
        }
    }

    private static WalletOperationResult Rejected(WalletOperationStatus status)
    {
        return new WalletOperationResult(status, Array.Empty<long>());
    }

    private static WalletOperationResult Succeeded(IReadOnlyList<LedgerEntry> rows)
    {
        return new WalletOperationResult(WalletOperationStatus.Succeeded, rows.Select(r => r.EntryId).ToList());
    }
}