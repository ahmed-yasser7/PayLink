using PayLink.Domain.Payments;

using Xunit;

namespace PayLink.Domain.Tests;

// Group 2: every event that brief section 2.5 does NOT allow must be refused, and the state must not change (FR-11).
// The three final states (Completed, Rejected, Refunded) are Group 3, where the answer is AlreadyFinal.
public class PaymentRefusedTransitionTests
{
    // Section 2.5 as a table: the ONLY events each non-final state accepts.
    private static readonly Dictionary<PaymentStatus, PaymentEvent[]> Allowed = new()
    {
        [PaymentStatus.Initiated] = new[] { PaymentEvent.ApproveAndHoldFunds, PaymentEvent.Reject },
        [PaymentStatus.FundsHeld] = new[] { PaymentEvent.SendToBiller },
        [PaymentStatus.SentToBiller] = new[] { PaymentEvent.ApplyBillerSuccess, PaymentEvent.ApplyBillerRefusal, PaymentEvent.MarkUnknown },
        [PaymentStatus.Unknown] = new[] { PaymentEvent.ApplyBillerSuccess, PaymentEvent.ApplyBillerRefusal },
        [PaymentStatus.Failed] = new[] { PaymentEvent.MarkRefunded }
    };

    /// <summary>Every (non-final state, event) pair that is NOT in the table above: 5 states x 7 events - 9 allowed = 26.</summary>
    public static IEnumerable<object[]> RefusedCases()
    {
        foreach (var (state, allowed) in Allowed)
        {
            foreach (var paymentEvent in Enum.GetValues<PaymentEvent>())
            {
                if (Array.IndexOf(allowed, paymentEvent) < 0)
                    yield return new object[] { state, paymentEvent };
            }
        }
    }

    [Theory]
    [MemberData(nameof(RefusedCases))]
    public void EventNotAllowedFromState_IsRefused_AndStateIsUnchanged(PaymentStatus state, PaymentEvent paymentEvent)
    {
        var payment = PaymentScenarios.Reach(state);

        var result = PaymentScenarios.Apply(payment, paymentEvent);

        Assert.Equal(TransitionStatus.InvalidTransition, result.Status);
        Assert.Equal(state, payment.Status);
    }

    // The same rule, named for the cases the brief stresses (these are also rows of the theory above).

    [Fact]
    public void Unknown_Refund_IsRefused_BecauseUnknownIsNeverRefundedAutomatically()
    {
        var payment = PaymentScenarios.Reach(PaymentStatus.Unknown);

        var result = payment.MarkRefunded(PaymentScenarios.T0);

        Assert.Equal(TransitionStatus.InvalidTransition, result.Status);
        Assert.Equal(PaymentStatus.Unknown, payment.Status);
    }

    [Fact]
    public void Initiated_SendToBiller_IsRefused_BecauseFundsMustBeHeldFirst()
    {
        var payment = PaymentScenarios.Reach(PaymentStatus.Initiated);

        var result = payment.SendToBiller(PaymentScenarios.T0);

        Assert.Equal(TransitionStatus.InvalidTransition, result.Status);
        Assert.Equal(PaymentStatus.Initiated, payment.Status);
    }

    [Fact]
    public void FundsHeld_BillerSuccess_IsRefused_BecauseTheBillerWasNeverCalled()
    {
        var payment = PaymentScenarios.Reach(PaymentStatus.FundsHeld);

        var result = payment.ApplyBillerSuccess(PaymentScenarios.T0);

        Assert.Equal(TransitionStatus.InvalidTransition, result.Status);
        Assert.Equal(PaymentStatus.FundsHeld, payment.Status);
    }
}