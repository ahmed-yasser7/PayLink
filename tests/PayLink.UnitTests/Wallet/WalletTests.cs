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

    [Fact]
    public void HoldFunds_MovesMoneyFromAvailableToHeld()
    {
        var wallet = new Wallet();
        wallet.Credit(500m, LedgerEntryType.TopUp, "TOP-1");

        wallet.HoldFunds(352.50m, "PAY-001");

        Assert.Equal(147.50m, wallet.AvailableBalance);
        Assert.Equal(352.50m, wallet.HeldBalance);
    }

    [Fact]
    public void HoldFunds_WithInsufficientFunds_ThrowsAndChangesNothing()
    {
        var wallet = new Wallet();
        wallet.Credit(100m, LedgerEntryType.TopUp, "TOP-1");

        Assert.Throws<InsufficientFundsException>(() => wallet.HoldFunds(352.50m, "PAY-002"));

        Assert.Equal(100m, wallet.AvailableBalance);
        Assert.Equal(0m, wallet.HeldBalance);
    }

    [Fact]
    public void SettleHold_SpendsTheHeldMoney()
    {
        var wallet = new Wallet();
        wallet.Credit(500m, LedgerEntryType.TopUp, "TOP-1");
        wallet.HoldFunds(352.50m, "PAY-001");

        wallet.SettleHold(352.50m, "PAY-001");

        Assert.Equal(147.50m, wallet.AvailableBalance);
        Assert.Equal(0m, wallet.HeldBalance);
    }

    [Fact]
    public void ReleaseHold_ReturnsTheMoneyToAvailable()
    {
        var wallet = new Wallet();
        wallet.Credit(500m, LedgerEntryType.TopUp, "TOP-1");
        wallet.HoldFunds(352.50m, "PAY-001");

        wallet.ReleaseHold(352.50m, "PAY-001");

        Assert.Equal(500m, wallet.AvailableBalance);
        Assert.Equal(0m, wallet.HeldBalance);
    }
    [Fact]
    public void SettleHold_WithoutAHold_Throws()
    {
        var wallet = new Wallet();
        wallet.Credit(500m, LedgerEntryType.TopUp, "TOP-1");

        Assert.Throws<InvalidOperationException>(() => wallet.SettleHold(100m, "PAY-404"));
    }

    [Fact]
    public void ReleaseHold_AfterTheHoldWasSettled_Throws()
    {
        var wallet = new Wallet();
        wallet.Credit(500m, LedgerEntryType.TopUp, "TOP-1");
        wallet.HoldFunds(100m, "PAY-001");
        wallet.SettleHold(100m, "PAY-001");

        Assert.Throws<InvalidOperationException>(() => wallet.ReleaseHold(100m, "PAY-001"));
    }

    [Fact]
    public void HoldFunds_WithTheSameReferenceTwice_HoldsOnlyOnce()
    {
        var wallet = new Wallet();
        wallet.Credit(500m, LedgerEntryType.TopUp, "TOP-1");

        wallet.HoldFunds(100m, "PAY-001");
        wallet.HoldFunds(100m, "PAY-001");

        Assert.Equal(400m, wallet.AvailableBalance);
        Assert.Equal(100m, wallet.HeldBalance);
    }
    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Credit_WithZeroOrNegativeAmount_Throws(double invalidAmount)
    {
        var wallet = new Wallet();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => wallet.Credit((decimal)invalidAmount, LedgerEntryType.TopUp, "TOP-1"));
    }

    [Fact]
    public void Balances_AlwaysEqualTheSumOfTheLedger()
    {
        var wallet = new Wallet();
        wallet.Credit(500m, LedgerEntryType.TopUp, "TOP-1");
        wallet.HoldFunds(100m, "A");
        wallet.SettleHold(100m, "A");
        wallet.HoldFunds(50m, "B");
        wallet.ReleaseHold(50m, "B");

        var available = wallet.Entries.Sum(e => e.EntryType switch
{
    LedgerEntryType.TopUp or LedgerEntryType.Refund or LedgerEntryType.Release
        or LedgerEntryType.FeeIncome or LedgerEntryType.AgentCommission => e.Amount,
    LedgerEntryType.Hold => -e.Amount,
    _ => 0m
});

        var held = wallet.Entries.Sum(e => e.EntryType switch
        {
            LedgerEntryType.Hold => e.Amount,
            LedgerEntryType.Release or LedgerEntryType.Capture => -e.Amount,
            _ => 0m
        });

        Assert.Equal(available, wallet.AvailableBalance);
        Assert.Equal(held, wallet.HeldBalance);
    }
}