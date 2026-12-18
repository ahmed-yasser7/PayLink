using PayLink.Application.Fraud;
using PayLink.Application.Wallets;
using PayLink.Domain.Payments;

namespace PayLink.UnitTests.Payments.PayBill;

/// <summary>
/// Initiated -> Rejected (brief 2.5): a fraud rule fails, or the wallet cannot hold the total.
/// A Rejected payment never held money and never reached the biller. FR-18: a clear reason.
/// Hard case 4: two payments, the balance covers one; the other is Rejected and nothing goes negative.
/// </summary>
public class PayBillRejectionTests
{
    // ---------- Fraud chain ----------

    [Fact]
    public async Task FraudRuleFails_PaymentIsRejected_NothingHeld_BillerNotCalled()
    {
        var bed = new PayBillTestBed();
        bed.Fraud.Result = FraudCheckResult.Reject(RejectionReason.DailyLimitExceeded, "Daily limit 5000.00 EGP exceeded.");

        var result = await bed.CreateService().PayAsync(PayBillTestBed.ElectricityBill());

        Assert.Equal(PaymentStatus.Rejected, result.Status);
        var saved = Assert.Single(bed.Payments.Saved);
        Assert.Equal(PaymentStatus.Rejected, saved.Status);
        Assert.Empty(bed.Wallets.Holds);
        Assert.Empty(bed.Biller.PayRequests);
    }

    [Fact]
    public async Task FraudChain_IsCheckedWithTheBillAndTheTotal()
    {
        var bed = new PayBillTestBed();

        await bed.CreateService().PayAsync(PayBillTestBed.ElectricityBill());

        var context = Assert.Single(bed.Fraud.Checked);
        Assert.Equal(PayBillTestBed.CustomerId, context.CustomerUserId);
        Assert.Equal(PayBillTestBed.ElectricityServiceId, context.ServiceId);
        Assert.Equal(350m, context.BillAmount.Amount);
        Assert.Equal(352.50m, context.TotalAmount.Amount);
        Assert.Equal(PayBillTestBed.Now, context.At);
    }

    [Theory]
    [InlineData(RejectionReason.AccountBlocked, "blocked")]
    [InlineData(RejectionReason.ServiceInactive, "not available")]
    [InlineData(RejectionReason.DailyLimitExceeded, "daily limit")]
    [InlineData(RejectionReason.VelocityExceeded, "too many payments")]
    [InlineData(RejectionReason.BelowMinimumAmount, "minimum")]
    [InlineData(RejectionReason.AboveMaximumAmount, "maximum")]
    public async Task EachFraudReason_GivesTheCustomerAClearSentence(RejectionReason reason, string expectedWords)
    {
        var bed = new PayBillTestBed();
        bed.Fraud.Result = FraudCheckResult.Reject(reason, "support detail");

        var result = await bed.CreateService().PayAsync(PayBillTestBed.ElectricityBill());

        Assert.Contains(expectedWords, result.CustomerMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("support detail", result.CustomerMessage);
        Assert.EndsWith(".", result.CustomerMessage);
    }

    [Fact]
    public async Task RejectedPayment_StoresTheCustomerReasonInItsHistory_AndAReplayReturnsIt()
    {
        var bed = new PayBillTestBed();
        bed.Fraud.Result = FraudCheckResult.Reject(RejectionReason.AccountBlocked, "The account is blocked.");
        var service = bed.CreateService();

        var first = await service.PayAsync(PayBillTestBed.ElectricityBill("idem-1"));
        var replay = await service.PayAsync(PayBillTestBed.ElectricityBill("idem-1"));

        var saved = Assert.Single(bed.Payments.Saved);
        Assert.Equal(first.CustomerMessage, saved.History[^1].Reason);
        Assert.True(replay.IsReplay);
        Assert.Equal(PaymentStatus.Rejected, replay.Status);
        Assert.Equal(first.CustomerMessage, replay.CustomerMessage);
    }

    // ---------- Wallet hold ----------

    [Fact]
    public async Task InsufficientFunds_PaymentIsRejected_BillerNotCalled()
    {
        var bed = new PayBillTestBed();
        bed.Wallets.HoldStatus = WalletOperationStatus.InsufficientFunds;

        var result = await bed.CreateService().PayAsync(PayBillTestBed.ElectricityBill());

        Assert.Equal(PaymentStatus.Rejected, result.Status);
        Assert.Contains("insufficient balance", result.CustomerMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(bed.Biller.PayRequests);
        Assert.Empty(bed.Wallets.Settles);
        Assert.Empty(bed.Wallets.Releases);
    }

    [Fact]
    public async Task WalletNotFound_PaymentIsRejectedWithAClearReason()
    {
        var bed = new PayBillTestBed();
        bed.Wallets.HoldStatus = WalletOperationStatus.WalletNotFound;

        var result = await bed.CreateService().PayAsync(PayBillTestBed.ElectricityBill());

        Assert.Equal(PaymentStatus.Rejected, result.Status);
        Assert.Contains("wallet", result.CustomerMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(bed.Biller.PayRequests);
    }

    [Fact]
    public async Task HardCase4_BalanceCoversOnlyOne_FirstCompletes_SecondIsRejected()
    {
        // The wallet module guarantees the balance never goes negative (C's concurrency tests on SQL Server).
        // Here: once the wallet refuses the second hold, PayBill must reject it and never call the biller.
        var bed = new PayBillTestBed();
        var service = bed.CreateService();

        var first = await service.PayAsync(PayBillTestBed.ElectricityBill("idem-1"));
        bed.Wallets.HoldStatus = WalletOperationStatus.InsufficientFunds;
        var second = await service.PayAsync(PayBillTestBed.ElectricityBill("idem-2"));

        Assert.Equal(PaymentStatus.Completed, first.Status);
        Assert.Equal(PaymentStatus.Rejected, second.Status);
        Assert.Single(bed.Biller.PayRequests);
        Assert.Single(bed.Wallets.Settles);
    }
}