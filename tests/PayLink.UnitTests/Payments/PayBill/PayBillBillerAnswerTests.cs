using PayLink.Application.Billers;
using PayLink.Application.Payments;
using PayLink.Application.Wallets;
using PayLink.Domain.Common;
using PayLink.Domain.Payments;

namespace PayLink.UnitTests.Payments.PayBill;

/// <summary>
/// What PayBill does with each biller answer after the money is held (brief 2.5):
///  Paid -> Completed, hold settled (full fee to PayLink, 40% commission to an agent).
///  Refused -> Failed -> hold released -> Refunded (hard case 3, AquaCo).
///  Pending -> stays SentToBiller until TopUpNet's callback (resolved through IPaymentResolver).
/// </summary>
public class PayBillBillerAnswerTests
{
    private const long WaterServiceId = 2;
    private const string AquaCo = "aquaco";
    private const long AgentId = 900;
    private const long AgentWalletId = 9000;

    // ---------- Paid ----------

    [Fact]
    public async Task Paid_PaymentCompletes_AndTheHoldIsSettledWithTheFullFee()
    {
        var bed = new PayBillTestBed();

        var result = await bed.CreateService().PayAsync(PayBillTestBed.ElectricityBill());

        Assert.Equal(PaymentStatus.Completed, result.Status);
        var settle = Assert.Single(bed.Wallets.Settles);
        Assert.Equal(PayBillTestBed.WalletId, settle.WalletId);
        Assert.Equal(result.Reference, settle.PaymentReference);
        Assert.Equal(Money.Egp(352.50m), settle.Total);
        Assert.Equal(Money.Egp(2.50m), settle.Fee);
        Assert.Null(settle.AgentWalletId);
        Assert.Equal(Money.Zero, settle.AgentCommission);
        Assert.Empty(bed.Wallets.Releases);
        Assert.Contains("completed", result.CustomerMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Paid_ThroughAnAgent_AgentGets40PercentOfTheFee_PayLinkStillGetsTheFullFee()
    {
        var bed = new PayBillTestBed();
        var command = PayBillTestBed.ElectricityBill() with { AgentUserId = AgentId, AgentWalletId = AgentWalletId };

        await bed.CreateService().PayAsync(command);

        var settle = Assert.Single(bed.Wallets.Settles);
        Assert.Equal(AgentWalletId, settle.AgentWalletId);
        Assert.Equal(Money.Egp(1.00m), settle.AgentCommission);
        Assert.Equal(Money.Egp(2.50m), settle.Fee);
        Assert.Equal(AgentId, settle.ActorUserId);
    }

    [Fact]
    public async Task Paid_HistoryShowsTheFullPathToCompleted()
    {
        var bed = new PayBillTestBed();

        await bed.CreateService().PayAsync(PayBillTestBed.ElectricityBill());

        var saved = Assert.Single(bed.Payments.Saved);
        Assert.Equal(
            new[] { PaymentStatus.Initiated, PaymentStatus.FundsHeld, PaymentStatus.SentToBiller, PaymentStatus.Completed },
            saved.History.Select(h => h.To));
    }

    // ---------- Refused (hard case 3) ----------

    [Fact]
    public async Task HardCase3_AquaCoRefuses_PaymentEndsRefunded_AndTheHoldIsReleased()
    {
        var (bed, aquaCo, service) = BedWithAquaCo();
        aquaCo.PayResult = new BillerPaymentResult(
            BillerPaymentStatus.Refused, null, BillerRefusalReason.AmountExceedsBill, "AQ-ERR-17");

        var result = await service.PayAsync(WaterBill());

        Assert.Equal(PaymentStatus.Refunded, result.Status);
        var release = Assert.Single(bed.Wallets.Releases);
        Assert.Equal(PayBillTestBed.WalletId, release.WalletId);
        Assert.Equal(result.Reference, release.PaymentReference);
        Assert.Empty(bed.Wallets.Settles);
    }

    [Fact]
    public async Task HardCase3_HistoryGoesThroughFailedBeforeRefunded()
    {
        var (bed, aquaCo, service) = BedWithAquaCo();
        aquaCo.PayResult = new BillerPaymentResult(
            BillerPaymentStatus.Refused, null, BillerRefusalReason.AmountExceedsBill, "AQ-ERR-17");

        await service.PayAsync(WaterBill());

        var saved = Assert.Single(bed.Payments.Saved);
        Assert.Equal(
            new[]
            {
                PaymentStatus.Initiated, PaymentStatus.FundsHeld, PaymentStatus.SentToBiller,
                PaymentStatus.Failed, PaymentStatus.Refunded
            },
            saved.History.Select(h => h.To));
    }

    [Theory]
    [InlineData(BillerRefusalReason.AmountExceedsBill, "more than the bill")]
    [InlineData(BillerRefusalReason.InvalidAccount, "account")]
    [InlineData(BillerRefusalReason.BillAlreadyPaid, "already paid")]
    [InlineData(BillerRefusalReason.BillerRejected, "refused")]
    [InlineData(BillerRefusalReason.Other, "refused")]
    public async Task HardCase3_EachRefusalReason_GivesTheCustomerAClearSentence(
        BillerRefusalReason reason, string expectedWords)
    {
        var (_, aquaCo, service) = BedWithAquaCo();
        aquaCo.PayResult = new BillerPaymentResult(BillerPaymentStatus.Refused, null, reason, "RAW-CODE-1");

        var result = await service.PayAsync(WaterBill());

        Assert.Contains(expectedWords, result.CustomerMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("RAW-CODE-1", result.CustomerMessage);
        Assert.EndsWith(".", result.CustomerMessage);
    }

    [Fact]
    public async Task HardCase3_FailedPaymentKeepsTheRefusalReasonForTheSms()
    {
        // The SMS is built from the Failed state change, so the refusal sentence must be on that history step.
        var (bed, aquaCo, service) = BedWithAquaCo();
        aquaCo.PayResult = new BillerPaymentResult(
            BillerPaymentStatus.Refused, null, BillerRefusalReason.AmountExceedsBill, "AQ-ERR-17");

        var result = await service.PayAsync(WaterBill());

        var saved = Assert.Single(bed.Payments.Saved);
        var failed = Assert.Single(saved.History, h => h.To == PaymentStatus.Failed);
        Assert.Equal(result.CustomerMessage, failed.Reason);
    }

    [Fact]
    public async Task Refused_ButTheReleaseFails_PaymentStaysFailed_NeverMarkedRefunded()
    {
        var (bed, aquaCo, _) = BedWithAquaCo();
        aquaCo.PayResult = new BillerPaymentResult(
            BillerPaymentStatus.Refused, null, BillerRefusalReason.AmountExceedsBill, "AQ-ERR-17");
        var wallet = new ReleaseFailsWallet(bed.Wallets);
        var service = CreateService(bed, aquaCo, wallet);

        var result = await service.PayAsync(WaterBill());

        Assert.Equal(PaymentStatus.Failed, result.Status);
        var saved = Assert.Single(bed.Payments.Saved);
        Assert.Equal(PaymentStatus.Failed, saved.Status);
    }

    // ---------- Pending (TopUpNet) ----------

    [Fact]
    public async Task Pending_PaymentStaysSentToBiller_MoneyStaysHeld_CustomerToldItIsBeingProcessed()
    {
        var bed = new PayBillTestBed();
        bed.Biller.PayResult = new BillerPaymentResult(BillerPaymentStatus.Pending, "TUN-1", null, null);

        var result = await bed.CreateService().PayAsync(PayBillTestBed.ElectricityBill());

        Assert.Equal(PaymentStatus.SentToBiller, result.Status);
        Assert.Single(bed.Wallets.Holds);
        Assert.Empty(bed.Wallets.Settles);
        Assert.Empty(bed.Wallets.Releases);
        Assert.Contains("being processed", result.CustomerMessage, StringComparison.OrdinalIgnoreCase);
    }

    // ---------- Helpers ----------

    private static PayBillCommand WaterBill() =>
        new(
            PayBillTestBed.CustomerId,
            PayBillTestBed.WalletId,
            WaterServiceId,
            new Dictionary<string, string> { ["accountNumber"] = "AQ-555" },
            Money.Egp(120m),
            "idem-water-1");

    private static (PayBillTestBed Bed, FakeBillerAdapter AquaCo, PayBillService Service) BedWithAquaCo()
    {
        var bed = new PayBillTestBed();
        var aquaCo = new FakeBillerAdapter();
        return (bed, aquaCo, CreateService(bed, aquaCo, bed.Wallets));
    }

    private static PayBillService CreateService(PayBillTestBed bed, FakeBillerAdapter aquaCo, IWalletService wallet)
    {
        bed.Services.Add(WaterServiceId, AquaCo);
        return new PayBillService(
            bed.Payments,
            bed.Services,
            bed.Fees,
            bed.Fraud,
            wallet,
            bed.WalletRecords,
            new FakeBillerAdapterFactory(AquaCo, aquaCo),
            bed.References,
            new FixedTimeProvider(PayBillTestBed.Now));
    }

    /// <summary>Behaves like the normal fake wallet, except that releasing a hold fails.</summary>
    private sealed class ReleaseFailsWallet(FakeWalletService inner) : IWalletService
    {
        public Task<WalletBalance?> GetBalanceAsync(long walletId, CancellationToken ct = default) =>
            inner.GetBalanceAsync(walletId, ct);

        public Task<WalletOperationResult> HoldFundsAsync(HoldRequest request, CancellationToken ct = default) =>
            inner.HoldFundsAsync(request, ct);

        public Task<WalletOperationResult> SettleHoldAsync(SettleRequest request, CancellationToken ct = default) =>
            inner.SettleHoldAsync(request, ct);

        public Task<WalletOperationResult> ReleaseHoldAsync(ReleaseRequest request, CancellationToken ct = default) =>
            Task.FromResult(new WalletOperationResult(WalletOperationStatus.HoldNotFound, Array.Empty<long>()));

        public Task<WalletOperationResult> CreditAsync(CreditRequest request, CancellationToken ct = default) =>
            inner.CreditAsync(request, ct);
    }
}