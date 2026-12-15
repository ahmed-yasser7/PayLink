using PayLink.Domain.Payments;

using Xunit;

namespace PayLink.Domain.Tests;

// TDD step 1 (red): Payment.History is empty today, so these fail until history is written.
// Group 4: every successful transition adds ONE record (from, to, reason, time); refused or ignored events add none.
// The first record is null -> Initiated, matching PaymentStateChanged.FromStatus = null for the first state.
public class PaymentHistoryTests
{
    private static readonly DateTimeOffset T0 = PaymentScenarios.T0;
    private static readonly DateTimeOffset T1 = T0.AddMinutes(1);
    private static readonly DateTimeOffset T2 = T0.AddMinutes(2);
    private static readonly DateTimeOffset T3 = T0.AddMinutes(3);

    [Fact]
    public void NewPayment_HistoryStartsWithInitiated()
    {
        var payment = PaymentScenarios.NewPayment();

        var entry = Assert.Single(payment.History);

        Assert.Null(entry.From);
        Assert.Equal(PaymentStatus.Initiated, entry.To);
        Assert.Null(entry.Reason);
        Assert.Equal(T0, entry.OccurredAt);
    }

    [Fact]
    public void Transition_AddsOneRecord_WithFromToAndTime()
    {
        var payment = PaymentScenarios.NewPayment();

        payment.ApproveAndHoldFunds(T1);

        Assert.Equal(2, payment.History.Count);
        var entry = payment.History[1];
        Assert.Equal(PaymentStatus.Initiated, entry.From);
        Assert.Equal(PaymentStatus.FundsHeld, entry.To);
        Assert.Null(entry.Reason);
        Assert.Equal(T1, entry.OccurredAt);
    }

    [Fact]
    public void Reject_RecordsTheReason()
    {
        var payment = PaymentScenarios.NewPayment();

        payment.Reject("Daily limit exceeded", T1);

        var entry = payment.History[1];
        Assert.Equal(PaymentStatus.Initiated, entry.From);
        Assert.Equal(PaymentStatus.Rejected, entry.To);
        Assert.Equal("Daily limit exceeded", entry.Reason);
        Assert.Equal(T1, entry.OccurredAt);
    }

    [Fact]
    public void BillerRefusal_RecordsTheReason()
    {
        var payment = PaymentScenarios.NewPayment();
        payment.ApproveAndHoldFunds(T1);
        payment.SendToBiller(T2);

        payment.ApplyBillerRefusal("Biller refused", T3);

        Assert.Equal(4, payment.History.Count);
        var entry = payment.History[3];
        Assert.Equal(PaymentStatus.SentToBiller, entry.From);
        Assert.Equal(PaymentStatus.Failed, entry.To);
        Assert.Equal("Biller refused", entry.Reason);
        Assert.Equal(T3, entry.OccurredAt);
    }

    [Fact]
    public void SuccessfulPayment_RecordsEveryStateInOrder()
    {
        var payment = PaymentScenarios.NewPayment();

        payment.ApproveAndHoldFunds(T1);
        payment.SendToBiller(T2);
        payment.ApplyBillerSuccess(T3);

        Assert.Equal(
            new PaymentStatus?[] { null, PaymentStatus.Initiated, PaymentStatus.FundsHeld, PaymentStatus.SentToBiller },
            payment.History.Select(h => h.From));
        Assert.Equal(
            new[] { PaymentStatus.Initiated, PaymentStatus.FundsHeld, PaymentStatus.SentToBiller, PaymentStatus.Completed },
            payment.History.Select(h => h.To));
    }

    [Fact]
    public void RefusedEvent_AddsNoHistoryRecord()
    {
        var payment = PaymentScenarios.Reach(PaymentStatus.FundsHeld);
        Assert.Equal(2, payment.History.Count);

        var result = payment.ApplyBillerSuccess(PaymentScenarios.T0);

        Assert.Equal(TransitionStatus.InvalidTransition, result.Status);
        Assert.Equal(2, payment.History.Count);
    }

    [Fact]
    public void IgnoredEventOnFinalState_AddsNoHistoryRecord()
    {
        var payment = PaymentScenarios.Reach(PaymentStatus.Completed);
        Assert.Equal(4, payment.History.Count);

        var result = payment.ApplyBillerSuccess(PaymentScenarios.T0);

        Assert.Equal(TransitionStatus.AlreadyFinal, result.Status);
        Assert.Equal(4, payment.History.Count);
    }
}