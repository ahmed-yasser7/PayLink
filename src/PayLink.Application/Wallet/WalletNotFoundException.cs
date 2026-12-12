namespace PayLink.Application.Wallets;

public class WalletNotFoundException : Exception
{
    public WalletNotFoundException(Guid walletId)
        : base($"Wallet {walletId} was not found")
    {
    }
}