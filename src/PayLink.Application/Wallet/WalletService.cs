using PayLink.Domain.Wallets;

namespace PayLink.Application.Wallets;

public class WalletService : IWalletService
{
    private readonly IWalletRepository _wallets;

    public WalletService(IWalletRepository wallets)
    {
        _wallets = wallets;
    }

    public async Task<Guid> CreateWalletAsync(Guid ownerAccountId)
    {
        var wallet = new Wallet { OwnerAccountId = ownerAccountId };

        await _wallets.AddAsync(wallet);
        await _wallets.SaveChangesAsync();

        return wallet.WalletId;
    }

    public async Task TopUpAsync(Guid walletId, decimal amount, string reference)
    {
        var wallet = await GetWalletAsync(walletId);

        wallet.Credit(amount, LedgerEntryType.TopUp, reference);

        await _wallets.SaveChangesAsync();
    }

    public async Task<Balance> GetBalanceAsync(Guid walletId)
    {
        var wallet = await GetWalletAsync(walletId);

        return new Balance(wallet.AvailableBalance, wallet.HeldBalance);
    }

    private async Task<Wallet> GetWalletAsync(Guid walletId)
    {
        return await _wallets.GetAsync(walletId)
            ?? throw new WalletNotFoundException(walletId);
    }
}