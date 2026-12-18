using PayLink.Application.Billers;
using PayLink.Application.Payments;
using PayLink.Domain.Common;

namespace PayLink.UnitTests.Payments.PayBill;

/// <summary>
/// FR-8: before paying, the customer sees the bill amount, PayLink's fee and the total (brief 2.2 steps 2 and 3:
/// 350.00 EGP due + 2.50 EGP fee = 352.50 EGP). Nothing is charged; the biller's answers are statuses.
/// </summary>
public class BillInquiryTests
{
    private static readonly Dictionary<string, string> Meter = new() { ["meterNumber"] = "12345678" };

    private static (BillInquiryService Service, InquiryAdapter Adapter) CreateService()
    {
        var lookup = new FakeServiceLookup();
        lookup.Add(PayBillTestBed.ElectricityServiceId, PayBillTestBed.ElectroCo);
        var adapter = new InquiryAdapter();
        var service = new BillInquiryService(
            lookup,
            new FakeBillerAdapterFactory(PayBillTestBed.ElectroCo, adapter),
            new FakeFeeCalculator(),
            new FixedTimeProvider(PayBillTestBed.Now));
        return (service, adapter);
    }

    [Fact]
    public async Task BillFound_ReturnsBillFeeAndTotal()
    {
        var (service, adapter) = CreateService();
        adapter.Result = new InquiryResult(InquiryStatus.Found, Money.Egp(350m), "BILL-1");

        var result = await service.InquireAsync(new BillInquiryCommand(PayBillTestBed.ElectricityServiceId, Meter));

        Assert.NotNull(result);
        Assert.Equal(InquiryStatus.Found, result.Status);
        Assert.Equal(Money.Egp(350m), result.BillAmount);
        Assert.Equal(Money.Egp(2.50m), result.Fee);
        Assert.Equal(Money.Egp(352.50m), result.Total);
        Assert.Equal("BILL-1", result.InquiryReference);
    }

    [Fact]
    public async Task BillFound_TheBillerIsAskedWithTheCustomersInputs()
    {
        var (service, adapter) = CreateService();

        await service.InquireAsync(new BillInquiryCommand(PayBillTestBed.ElectricityServiceId, Meter));

        var request = Assert.Single(adapter.Requests);
        Assert.Equal(PayBillTestBed.ElectricityServiceId, request.ServiceId);
        Assert.Equal("12345678", request.Inputs["meterNumber"]);
    }

    [Theory]
    [InlineData(InquiryStatus.BillNotFound, "not found")]
    [InlineData(InquiryStatus.NothingDue, "nothing to pay")]
    [InlineData(InquiryStatus.Unavailable, "try again later")]
    public async Task NoBillToPay_NoFee_ZeroTotal_AndAClearMessage(InquiryStatus status, string expectedWords)
    {
        var (service, adapter) = CreateService();
        adapter.Result = new InquiryResult(status, Money.Zero, null);

        var result = await service.InquireAsync(new BillInquiryCommand(PayBillTestBed.ElectricityServiceId, Meter));

        Assert.NotNull(result);
        Assert.Equal(status, result.Status);
        Assert.Equal(Money.Zero, result.Fee);
        Assert.Equal(Money.Zero, result.Total);
        Assert.Contains(expectedWords, result.CustomerMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task UnknownService_ReturnsNull()
    {
        var (service, adapter) = CreateService();

        var result = await service.InquireAsync(new BillInquiryCommand(424242, Meter));

        Assert.Null(result);
        Assert.Empty(adapter.Requests);
    }

    /// <summary>A biller adapter whose inquiry answer the test chooses.</summary>
    private sealed class InquiryAdapter : IBillerAdapter
    {
        public InquiryResult Result { get; set; } = new(InquiryStatus.Found, Money.Egp(350m), "BILL-1");
        public List<InquiryRequest> Requests { get; } = new();

        public Task<InquiryResult> InquireAsync(InquiryRequest request, CancellationToken ct = default)
        {
            Requests.Add(request);
            return Task.FromResult(Result);
        }

        public Task<BillerPaymentResult> PayAsync(BillerPaymentRequest request, CancellationToken ct = default) =>
            throw new NotSupportedException("An inquiry never pays.");

        public Task<BillerStatusResult> QueryStatusAsync(string paymentReference, CancellationToken ct = default) =>
            throw new NotSupportedException("An inquiry never queries a payment.");
    }
}