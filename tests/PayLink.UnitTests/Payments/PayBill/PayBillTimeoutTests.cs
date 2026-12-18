using PayLink.Application.Billers;
using PayLink.Domain.Common;
using PayLink.Domain.Payments;

namespace PayLink.UnitTests.Payments.PayBill;

/// <summary>
/// Hard case 2 (FR-13): ElectroCo takes 12 seconds to answer. The adapter enforces the 10 s timeout
/// and returns TimedOut. Required: payment becomes Unknown, the customer is told it is being processed,
/// and the money stays held (never refunded automatically).
/// </summary>
public class PayBillTimeoutTests
{
    private static PayBillTestBed BedWithSlowElectroCo()
    {
        var bed = new PayBillTestBed();
        bed.Biller.PayResult = new BillerPaymentResult(BillerPaymentStatus.TimedOut, null, null, "timeout after 10 s");
        return bed;
    }

    [Fact]
    public async Task BillerTimesOut_PaymentBecomesUnknown()
    {
        var bed = BedWithSlowElectroCo();

        var result = await bed.CreateService().PayAsync(PayBillTestBed.ElectricityBill());

        Assert.Equal(PaymentStatus.Unknown, result.Status);
        var saved = Assert.Single(bed.Payments.Saved);
        Assert.Equal(PaymentStatus.Unknown, saved.Status);
    }

    [Fact]
    public async Task BillerTimesOut_MoneyStaysHeld_NothingSettledOrReleased()
    {
        var bed = BedWithSlowElectroCo();

        await bed.CreateService().PayAsync(PayBillTestBed.ElectricityBill());

        var hold = Assert.Single(bed.Wallets.Holds);
        Assert.Equal(Money.Egp(352.50m), hold.Total);
        Assert.Empty(bed.Wallets.Settles);
        Assert.Empty(bed.Wallets.Releases);
    }

    [Fact]
    public async Task BillerTimesOut_CustomerIsToldItIsBeingProcessed()
    {
        var bed = BedWithSlowElectroCo();

        var result = await bed.CreateService().PayAsync(PayBillTestBed.ElectricityBill());

        Assert.Contains("being processed", result.CustomerMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BillerTimesOut_HistoryShowsTheFullPathToUnknown()
    {
        var bed = BedWithSlowElectroCo();

        await bed.CreateService().PayAsync(PayBillTestBed.ElectricityBill());

        var saved = Assert.Single(bed.Payments.Saved);
        Assert.Equal(
            new[] { PaymentStatus.Initiated, PaymentStatus.FundsHeld, PaymentStatus.SentToBiller, PaymentStatus.Unknown },
            saved.History.Select(h => h.To));
    }

    [Fact]
    public async Task BillerIsSentOnlyTheBillAmountWithThePaymentReference()
    {
        var bed = BedWithSlowElectroCo();

        var result = await bed.CreateService().PayAsync(PayBillTestBed.ElectricityBill());

        var request = Assert.Single(bed.Biller.PayRequests);
        Assert.Equal(Money.Egp(350m), request.BillAmount);
        Assert.Equal(result.Reference, request.PaymentReference);
    }
}