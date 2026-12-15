using PayLink.Domain.Payments;

using Xunit;

namespace PayLink.Domain.Tests;

// Group 1: every transition ALLOWED by brief section 2.5 (the refused ones are Group 2).
// Refactored: payments in a given state now come from the shared PaymentScenarios helper.
public class PaymentTransitionTests
{
    private static readonly DateTimeOffset T0 = PaymentScenarios.T0;

    private static void AssertApplied(TransitionResult result, Payment payment, PaymentStatus expected)
    {
        Assert.Equal(TransitionStatus.Applied, result.Status);
        Assert.Equal(expected, payment.Status);
    }

    // ---------- from Initiated ----------

    [Fact]
    public void Initiated_ChecksPassAndFundsEnough_GoesToFundsHeld()
    {
        var p = PaymentScenarios.NewPayment();
        AssertApplied(p.ApproveAndHoldFunds(T0), p, PaymentStatus.FundsHeld);
    }

    [Fact]
    public void Initiated_FraudCheckFails_GoesToRejected()
    {
        var p = PaymentScenarios.NewPayment();
        AssertApplied(p.Reject("Daily limit exceeded", T0), p, PaymentStatus.Rejected);
    }

    [Fact]
    public void Initiated_InsufficientFunds_GoesToRejected()
    {
        var p = PaymentScenarios.NewPayment();
        AssertApplied(p.Reject("Insufficient funds", T0), p, PaymentStatus.Rejected);
    }

    // ---------- from FundsHeld ----------

    [Fact]
    public void FundsHeld_RequestSent_GoesToSentToBiller()
    {
        var p = PaymentScenarios.Reach(PaymentStatus.FundsHeld);
        AssertApplied(p.SendToBiller(T0), p, PaymentStatus.SentToBiller);
    }

    // ---------- from SentToBiller ----------

    [Fact]
    public void SentToBiller_BillerConfirms_GoesToCompleted()
    {
        var p = PaymentScenarios.Reach(PaymentStatus.SentToBiller);
        AssertApplied(p.ApplyBillerSuccess(T0), p, PaymentStatus.Completed);
    }

    [Fact]
    public void SentToBiller_BillerRefuses_GoesToFailed()
    {
        var p = PaymentScenarios.Reach(PaymentStatus.SentToBiller);
        AssertApplied(p.ApplyBillerRefusal("Biller refused", T0), p, PaymentStatus.Failed);
    }

    [Fact]
    public void SentToBiller_Timeout_GoesToUnknown()
    {
        var p = PaymentScenarios.Reach(PaymentStatus.SentToBiller);
        AssertApplied(p.MarkUnknown(T0), p, PaymentStatus.Unknown);
    }

    // ---------- from Unknown ----------

    [Fact]
    public void Unknown_LaterConfirmed_GoesToCompleted()
    {
        var p = PaymentScenarios.Reach(PaymentStatus.Unknown);
        AssertApplied(p.ApplyBillerSuccess(T0), p, PaymentStatus.Completed);
    }

    [Fact]
    public void Unknown_LaterRefused_GoesToFailed()
    {
        var p = PaymentScenarios.Reach(PaymentStatus.Unknown);
        AssertApplied(p.ApplyBillerRefusal("Reconciliation found no payment", T0), p, PaymentStatus.Failed);
    }

    // ---------- from Failed ----------

    [Fact]
    public void Failed_HoldReleased_GoesToRefunded()
    {
        var p = PaymentScenarios.Reach(PaymentStatus.Failed);
        AssertApplied(p.MarkRefunded(T0), p, PaymentStatus.Refunded);
    }
}