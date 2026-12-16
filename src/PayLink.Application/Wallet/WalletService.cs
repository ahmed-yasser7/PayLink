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

        if (HasEntry(wallet, LedgerEntryType.Hold, request.PaymentReference))
            return Rejected(WalletOperationStatus.AlreadyApplied);

        if (wallet.AvailableBalance < request.Total)
            return Rejected(WalletOperationStatus.InsufficientFunds);

        var rows = wallet.HoldFunds(request.Total, request.PaymentReference);

        await _wallets.SaveChangesAsync();

        return new WalletOperationResult(WalletOperationStatus.Succeeded, rows.Select(r => r.EntryId).ToList());
    }

    // Temporary: each of these gets its own test cycle next.
    public Task<WalletOperationResult> SettleHoldAsync(SettleRequest request, CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<WalletOperationResult> ReleaseHoldAsync(ReleaseRequest request, CancellationToken ct = default)
        => throw new NotImplementedException();

    public Task<WalletOperationResult> CreditAsync(CreditRequest request, CancellationToken ct = default)
        => throw new NotImplementedException();

    private static bool HasEntry(Wallet wallet, LedgerEntryType type, string reference)
    {
        return wallet.Entries.Any(e => e.EntryType == type && e.ReferenceId == reference);
    }

    private static WalletOperationResult Rejected(WalletOperationStatus status)
    {
        return new WalletOperationResult(status, Array.Empty<long>());
    }
}