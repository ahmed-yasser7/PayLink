using PayLink.Domain.Common;
using PayLink.Domain.Payments;

namespace PayLink.UnitTests.Payments.PayBill;

/// <summary>
/// Hard case 1 (FR-10): the app sends the same payment twice because the network was slow.
/// Required: one payment, one charge; the second request returns the first result.
/// </summary>
public class PayBillIdempotencyTests
{
    [Fact]
    public async Task SameKeyTwice_CreatesOnePaymentHoldsOnceAndCallsTheBillerOnce()
    {
        var bed = new PayBillTestBed();
        var service = bed.CreateService();

        await service.PayAsync(PayBillTestBed.ElectricityBill("idem-1"));
        await service.PayAsync(PayBillTestBed.ElectricityBill("idem-1"));

        Assert.Single(bed.Payments.Saved);
        Assert.Single(bed.Wallets.Holds);
        Assert.Single(bed.Wallets.Settles);
        Assert.Single(bed.Biller.PayRequests);
    }

    [Fact]
    public async Task SameKeyTwice_SecondRequestReturnsTheFirstResult()
    {
        var bed = new PayBillTestBed();
        var service = bed.CreateService();

        var first = await service.PayAsync(PayBillTestBed.ElectricityBill("idem-1"));
        var second = await service.PayAsync(PayBillTestBed.ElectricityBill("idem-1"));

        Assert.False(first.IsReplay);
        Assert.True(second.IsReplay);
        Assert.Equal(first.Reference, second.Reference);
        Assert.Equal(first.Status, second.Status);
        Assert.Equal(first.Total, second.Total);
    }

    [Fact]
    public async Task DifferentKeys_AreTwoSeparatePayments()
    {
        var bed = new PayBillTestBed();
        var service = bed.CreateService();

        var first = await service.PayAsync(PayBillTestBed.ElectricityBill("idem-1"));
        var second = await service.PayAsync(PayBillTestBed.ElectricityBill("idem-2"));

        Assert.NotEqual(first.Reference, second.Reference);
        Assert.Equal(2, bed.Payments.Saved.Count);
        Assert.Equal(2, bed.Wallets.Holds.Count);
    }

    [Fact]
    public async Task TwoIdenticalRequestsAtTheSameMoment_LoserReturnsTheWinnersResultWithoutCharging()
    {
        // The other request saved its payment between our lookup and our insert,
        // so the database unique index on (customer, idempotency key) rejects our insert.
        var bed = new PayBillTestBed();
        var winner = Payment.Create(
            "PL-WIN", PayBillTestBed.CustomerId, PayBillTestBed.ElectroCo, "idem-1",
            Money.Egp(350m), Money.Egp(2.50m), PayBillTestBed.Now);
        bed.Payments.SimulateConcurrentDuplicate(winner);
        var service = bed.CreateService();

        var result = await service.PayAsync(PayBillTestBed.ElectricityBill("idem-1"));

        Assert.True(result.IsReplay);
        Assert.Equal("PL-WIN", result.Reference);
        Assert.Empty(bed.Wallets.Holds);
        Assert.Empty(bed.Biller.PayRequests);
    }
}