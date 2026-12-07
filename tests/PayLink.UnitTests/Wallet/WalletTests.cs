using PayLink.Domain.Wallets;

namespace PayLink.UnitTests.Wallets;

public class WalletTests
{
    [Fact]
    public void Credit_IncreasesAvailableBalance()
    {
        var wallet = new Wallet();

        wallet.Credit(500m, LedgerEntryType.TopUp, "TOP-1");

        Assert.Equal(500m, wallet.AvailableBalance);
    }
}