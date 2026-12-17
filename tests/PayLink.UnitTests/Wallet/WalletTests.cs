using PayLink.Domain.Common;
using PayLink.Domain.Wallets;
namespace PayLink.UnitTests.Wallets;

public class WalletTests
{
    private static Money Egp(decimal value) => Money.Egp(value);
    [Fact]
    public void Credit_IncreasesAvailableBalance()
    {
        var wallet = new Wallet();

        wallet.Credit(Egp(500m), LedgerEntryType.TopUp, "TOP-1");

        Assert.Equal(Egp(500m), wallet.AvailableBalance);

    }

    [Fact]
    public void HoldFunds_MovesMoneyFromAvailableToHeld()
    {
        var wallet = new Wallet();
        wallet.Credit(Egp(500m), LedgerEntryType.TopUp, "TOP-1");

        wallet.HoldFunds(Egp(352.50m), "PAY-001");

        Assert.Equal(Egp(147.50m), wallet.AvailableBalance);
        Assert.Equal(Egp(352.50m), wallet.HeldBalance);
    }

    [Fact]
    public void HoldFunds_WithInsufficientFunds_ThrowsAndChangesNothing()
    {
        var wallet = new Wallet();
        wallet.Credit(Egp(100m), LedgerEntryType.TopUp, "TOP-1");

        Assert.Throws<InsufficientFundsException>(() => wallet.HoldFunds(Egp(352.50m), "PAY-002"));

        Assert.Equal(Egp(100m), wallet.AvailableBalance);
        Assert.Equal(Egp(0m), wallet.HeldBalance);
    }

    [Fact]
    public void SettleHold_SpendsTheHeldMoney()
    {
        var wallet = new Wallet();
        wallet.Credit(Egp(500m), LedgerEntryType.TopUp, "TOP-1");
        wallet.HoldFunds(Egp(352.50m), "PAY-001");

        wallet.SettleHold(Egp(352.50m), "PAY-001");

        Assert.Equal(Egp(147.50m), wallet.AvailableBalance);
        Assert.Equal(Egp(0m), wallet.HeldBalance);
    }

    [Fact]
    public void ReleaseHold_ReturnsTheMoneyToAvailable()
    {
        var wallet = new Wallet();
        wallet.Credit(Egp(500m), LedgerEntryType.TopUp, "TOP-1");
        wallet.HoldFunds(Egp(352.50m), "PAY-001");

        wallet.ReleaseHold(Egp(352.50m), "PAY-001");

        Assert.Equal(Egp(500m), wallet.AvailableBalance);
        Assert.Equal(Egp(0m), wallet.HeldBalance);
    }
    [Fact]
    public void SettleHold_WithoutAHold_Throws()
    {
        var wallet = new Wallet();
        wallet.Credit(Egp(500m), LedgerEntryType.TopUp, "TOP-1");

        Assert.Throws<InvalidOperationException>(() => wallet.SettleHold(Egp(100m), "PAY-404"));
    }

    [Fact]
    public void ReleaseHold_AfterTheHoldWasSettled_Throws()
    {
        var wallet = new Wallet();
        wallet.Credit(Egp(500m), LedgerEntryType.TopUp, "TOP-1");
        wallet.HoldFunds(Egp(100m), "PAY-001");
        wallet.SettleHold(Egp(100m), "PAY-001");

        Assert.Throws<InvalidOperationException>(() => wallet.ReleaseHold(Egp(100m), "PAY-001"));
    }

    [Fact]
    public void HoldFunds_WithTheSameReferenceTwice_HoldsOnlyOnce()
    {
        var wallet = new Wallet();
        wallet.Credit(Egp(500m), LedgerEntryType.TopUp, "TOP-1");

        wallet.HoldFunds(Egp(100m), "PAY-001");
        wallet.HoldFunds(Egp(100m), "PAY-001");

        Assert.Equal(Egp(400m), wallet.AvailableBalance);
        Assert.Equal(Egp(100m), wallet.HeldBalance);
    }
    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Credit_WithZeroOrNegativeAmount_Throws(double invalidAmount)
    {
        var wallet = new Wallet();

        Assert.Throws<ArgumentOutOfRangeException>(
    () => wallet.Credit(Egp((decimal)invalidAmount), LedgerEntryType.TopUp, "TOP-1"));
    }

    [Fact]
    public void Balances_AlwaysEqualTheSumOfTheLedger()
    {
        var wallet = new Wallet();
        wallet.Credit(Egp(500m), LedgerEntryType.TopUp, "TOP-1");
        wallet.HoldFunds(Egp(100m), "A");
        wallet.SettleHold(Egp(100m), "A");
        wallet.HoldFunds(Egp(50m), "B");
        wallet.ReleaseHold(Egp(50m), "B");

        Assert.Equal(SumOf(wallet, BalanceBucket.Available), wallet.AvailableBalance.Amount);
        Assert.Equal(SumOf(wallet, BalanceBucket.Held), wallet.HeldBalance.Amount);
    }

    private static decimal SumOf(Wallet wallet, BalanceBucket bucket)
    {
        return wallet.Entries
            .Where(e => e.Bucket == bucket)
            .Sum(e => e.Direction == LedgerDirection.Credit ? e.Amount.Amount : -e.Amount.Amount);
    }
    [Fact]
    public void Credit_WritesOneCreditRowOnTheAvailableBucket()
    {
        var wallet = new Wallet();

        var rows = wallet.Credit(Egp(500m), LedgerEntryType.TopUp, "TOP-1");

        var row = Assert.Single(rows);
        Assert.Equal(LedgerDirection.Credit, row.Direction);
        Assert.Equal(BalanceBucket.Available, row.Bucket);
        Assert.Equal(Egp(500m), row.Amount);
        Assert.Equal(Egp(500m), row.BalanceAfter);
    }

    [Fact]
    public void HoldFunds_WritesADebitOnAvailableAndACreditOnHeld()
    {
        var wallet = new Wallet();
        wallet.Credit(Egp(500m), LedgerEntryType.TopUp, "TOP-1");

        var rows = wallet.HoldFunds(Egp(352.50m), "PAY-001");

        Assert.Equal(2, rows.Count);
        Assert.Contains(rows, r => r.Direction == LedgerDirection.Debit
            && r.Bucket == BalanceBucket.Available && r.BalanceAfter == Egp(147.50m));
        Assert.Contains(rows, r => r.Direction == LedgerDirection.Credit
            && r.Bucket == BalanceBucket.Held && r.BalanceAfter == Egp(352.50m));
    }
    [Fact]
    public void Debit_WritesOneDebitRowOnTheAvailableBucket()
    {
        var wallet = new Wallet();
        wallet.Credit(Egp(10m), LedgerEntryType.FeeIncome, "PAY-001");

        var rows = wallet.Debit(Egp(4m), LedgerEntryType.AgentCommission, "PAY-001");

        var row = Assert.Single(rows);
        Assert.Equal(LedgerDirection.Debit, row.Direction);
        Assert.Equal(BalanceBucket.Available, row.Bucket);
        Assert.Equal(Egp(6m), wallet.AvailableBalance);
    }

    [Fact]
    public void Debit_WithInsufficientFunds_ThrowsAndChangesNothing()
    {
        var wallet = new Wallet();
        wallet.Credit(Egp(1m), LedgerEntryType.FeeIncome, "PAY-001");

        Assert.Throws<InsufficientFundsException>(
            () => wallet.Debit(Egp(4m), LedgerEntryType.AgentCommission, "PAY-001"));
        Assert.Equal(Egp(1m), wallet.AvailableBalance);
    }
}