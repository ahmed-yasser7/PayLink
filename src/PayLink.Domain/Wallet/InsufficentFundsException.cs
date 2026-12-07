namespace PayLink.Domain.Wallets;

public class InsufficientFundsException : Exception
{
    public InsufficientFundsException(Guid walletId, decimal amount)
        : base($"Wallet {walletId} cannot cover {amount}")
    {
    }
}