using PayLink.Domain.Wallets;

namespace PayLink.Application.Wallets;

public interface IWalletRepository
{
    Task<Wallet?> GetAsync(long walletId);
    Task AddAsync(Wallet wallet);
    Task SaveChangesAsync();
    Task<Wallet?> GetSystemWalletAsync();
}