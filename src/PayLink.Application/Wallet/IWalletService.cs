namespace PayLink.Application.Wallets;

public record Balance(decimal Available, decimal Held);

public interface IWalletService
{
    Task<Guid> CreateWalletAsync(Guid ownerAccountId);
    Task TopUpAsync(Guid walletId, decimal amount, string reference);
    Task<Balance> GetBalanceAsync(Guid walletId);
}