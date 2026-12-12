using PayLink.Domain.Wallets;

namespace PayLink.Application.Wallets;

public interface IWalletRepository
{
    Task<Wallet?> GetAsync(Guid walletId);
    Task AddAsync(Wallet wallet);
    Task SaveChangesAsync();
}