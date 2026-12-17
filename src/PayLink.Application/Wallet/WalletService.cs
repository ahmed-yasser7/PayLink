using PayLink.Domain.Common;
using PayLink.Domain.Wallets;

namespace PayLink.Application.Wallets;

public class WalletService : IWalletService
{
    private readonly IWalletRepository _wallets;

    public WalletService(IWalletRepository wallets)
    {
        _wallets = wallets;
    }

    public async Task<WalletBalance?> GetBalanceAsync(long walletId, CancellationToken ct = default)
    {
        var wallet = await _wallets.GetAsync(walletId);

        if (wallet is null)
            return null;

        return new WalletBalance(wallet.WalletId, wallet.AvailableBalance, wallet.HeldBalance);
    }

    public async Task<WalletOperationResult> HoldFundsAsync(HoldRequest request, CancellationToken ct = default)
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

    // Temporary: each of these gets its own test cycle next.
    public Task<WalletOperationResult> SettleHoldAsync(SettleRequest request, CancellationToken ct = default)
        => throw new NotImplementedException();

    public async Task<WalletOperationResult> ReleaseHoldAsync(ReleaseRequest request, CancellationToken ct = default)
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

    public async Task<WalletOperationResult> CreditAsync(CreditRequest request, CancellationToken ct = default)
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
    private static bool HasEntry(Wallet wallet, LedgerEntryType type, string reference)
    {
        return wallet.Entries.Any(e => e.EntryType == type && e.ReferenceId == reference);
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