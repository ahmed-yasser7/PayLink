using PayLink.Domain.Common;
using PayLink.Domain.Payments;
using PayLink.Domain.Reconciliation;

namespace PayLink.UnitTests.Reconciliation;

public class ReconcilerTests
{
    private static readonly Money Fifty = Money.Egp(50m);

    [Fact]
    public void Hard_case_7_failed_payment_that_the_biller_settled_is_flagged()
    {
        var settlement = new[] { new SettlementLine("PAY-1", Fifty) };
        var payments = new[] { new RecordedPayment("PAY-1", PaymentStatus.Failed, Fifty) };

        var report = Reconciler.Compare(settlement, payments);

        var difference = Assert.Single(report);
        Assert.Equal("PAY-1", difference.Reference);
        Assert.Equal(DifferenceKind.NotCompletedButSettled, difference.Kind);
    }

    [Fact]
    public void Matching_completed_payment_gives_no_differences()
    {
        var settlement = new[] { new SettlementLine("PAY-1", Fifty) };
        var payments = new[] { new RecordedPayment("PAY-1", PaymentStatus.Completed, Fifty) };

        Assert.Empty(Reconciler.Compare(settlement, payments));
    }

    [Fact]
    public void Payment_only_in_the_settlement_file_is_missing_at_PayLink()
    {
        var settlement = new[] { new SettlementLine("PAY-9", Fifty) };

        var report = Reconciler.Compare(settlement, []);

        Assert.Equal(DifferenceKind.MissingAtPayLink, Assert.Single(report).Kind);
    }

    [Fact]
    public void Completed_payment_not_in_the_settlement_file_is_missing_at_biller()
    {
        var payments = new[] { new RecordedPayment("PAY-2", PaymentStatus.Completed, Fifty) };

        var report = Reconciler.Compare([], payments);

        Assert.Equal(DifferenceKind.MissingAtBiller, Assert.Single(report).Kind);
    }

    [Fact]
    public void Different_amounts_are_flagged()
    {
        var settlement = new[] { new SettlementLine("PAY-3", Money.Egp(40m)) };
        var payments = new[] { new RecordedPayment("PAY-3", PaymentStatus.Completed, Fifty) };

        var report = Reconciler.Compare(settlement, payments);

        Assert.Equal(DifferenceKind.AmountMismatch, Assert.Single(report).Kind);
    }
}