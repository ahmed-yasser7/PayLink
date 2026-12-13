namespace PayLink.Domain.Wallets;

public class InsufficientFundsException : Exception
{
    public InsufficientFundsException(long walletId, decimal amount)
        : base($"Wallet {walletId} cannot cover {amount}")
    {
    }
}