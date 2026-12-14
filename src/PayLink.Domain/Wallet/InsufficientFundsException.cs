namespace PayLink.Domain.Wallets;

using PayLink.Domain.Common;
public class InsufficientFundsException : Exception
{
    public InsufficientFundsException(long walletId, Money amount)
        : base($"Wallet {walletId} cannot cover {amount}")
    {
    }
}