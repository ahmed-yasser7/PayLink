using PayLink.Domain.Common;
using PayLink.Domain.Payments;

using Xunit;

namespace PayLink.Domain.Tests;

// TDD step 1 (red): commit this file together with the Payment stub, BEFORE the real state machine exists.
// Group 1: every transition ALLOWED by brief section 2.5 (the refused ones are Group 2).
public class PaymentTransitionTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);

    // ---------- helpers: walk a payment to the state a test starts from ----------

    private static Payment NewPayment() =>
        Payment.Create("PL-0001", Money.Egp(350m), Money.Egp(2.50m), T0);

    private static Payment InFundsHeld()
    {
        var p = NewPayment();
        p.ApproveAndHoldFunds(T0);
        return p;
    }

    private static Payment InSentToBiller()
    {
        var p = InFundsHeld();
        p.SendToBiller(T0);
        return p;
    }

    private static Payment InUnknown()
    {
        var p = InSentToBiller();
        p.MarkUnknown(T0);
        return p;
    }

    private static Payment InFailed()
    {
        var p = InSentToBiller();
        p.ApplyBillerRefusal("Biller refused", T0);
        return p;
    }

    private static void AssertApplied(TransitionResult result, Payment payment, PaymentStatus expected)
    {
        Assert.Equal(TransitionStatus.Applied, result.Status);
        Assert.Equal(expected, payment.Status);
    }

    // ---------- from Initiated ----------

    [Fact]
    public void Initiated_ChecksPassAndFundsEnough_GoesToFundsHeld()
    {
        var p = NewPayment();
        AssertApplied(p.ApproveAndHoldFunds(T0), p, PaymentStatus.FundsHeld);
    }

    [Fact]
    public void Initiated_FraudCheckFails_GoesToRejected()
    {
        var p = NewPayment();
        AssertApplied(p.Reject("Daily limit exceeded", T0), p, PaymentStatus.Rejected);
    }

    [Fact]
    public void Initiated_InsufficientFunds_GoesToRejected()
    {
        var p = NewPayment();
        AssertApplied(p.Reject("Insufficient funds", T0), p, PaymentStatus.Rejected);
    }

    // ---------- from FundsHeld ----------

    [Fact]
    public void FundsHeld_RequestSent_GoesToSentToBiller()
    {
        var p = InFundsHeld();
        AssertApplied(p.SendToBiller(T0), p, PaymentStatus.SentToBiller);
    }

    // ---------- from SentToBiller ----------

    [Fact]
    public void SentToBiller_BillerConfirms_GoesToCompleted()
    {
        var p = InSentToBiller();
        AssertApplied(p.ApplyBillerSuccess(T0), p, PaymentStatus.Completed);
    }

    [Fact]
    public void SentToBiller_BillerRefuses_GoesToFailed()
    {
        var p = InSentToBiller();
        AssertApplied(p.ApplyBillerRefusal("Biller refused", T0), p, PaymentStatus.Failed);
    }

    [Fact]
    public void SentToBiller_Timeout_GoesToUnknown()
    {
        var p = InSentToBiller();
        AssertApplied(p.MarkUnknown(T0), p, PaymentStatus.Unknown);
    }

    // ---------- from Unknown ----------

    [Fact]
    public void Unknown_LaterConfirmed_GoesToCompleted()
    {
        var p = InUnknown();
        AssertApplied(p.ApplyBillerSuccess(T0), p, PaymentStatus.Completed);
    }

    [Fact]
    public void Unknown_LaterRefused_GoesToFailed()
    {
        var p = InUnknown();
        AssertApplied(p.ApplyBillerRefusal("Reconciliation found no payment", T0), p, PaymentStatus.Failed);
    }

    // ---------- from Failed ----------

    [Fact]
    public void Failed_HoldReleased_GoesToRefunded()
    {
        var p = InFailed();
        AssertApplied(p.MarkRefunded(T0), p, PaymentStatus.Refunded);
    }
}