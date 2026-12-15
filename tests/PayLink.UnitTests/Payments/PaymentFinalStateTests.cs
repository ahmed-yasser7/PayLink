using PayLink.Domain.Payments;

using Xunit;

namespace PayLink.Domain.Tests;

// TDD step 1 (red): these fail today because final states answer InvalidTransition instead of AlreadyFinal.
// Group 3: Completed, Rejected and Refunded are final (brief section 2.5). Any event sent to them is ignored
// and reported as AlreadyFinal, which is the base of hard case 6 (duplicate callback: complete once, ignore the second).
public class PaymentFinalStateTests
{
    /// <summary>Every (final state, event) pair: 3 final states x 7 events = 21.</summary>
    public static IEnumerable<object[]> FinalStateCases()
    {
        var finalStates = new[] { PaymentStatus.Completed, PaymentStatus.Rejected, PaymentStatus.Refunded };

        foreach (var state in finalStates)
        {
            foreach (var paymentEvent in Enum.GetValues<PaymentEvent>())
                yield return new object[] { state, paymentEvent };
        }
    }

    [Theory]
    [MemberData(nameof(FinalStateCases))]
    public void FinalState_IgnoresEveryEvent_ReturnsAlreadyFinal_AndStateIsUnchanged(PaymentStatus state, PaymentEvent paymentEvent)
    {
        var payment = PaymentScenarios.Reach(state);

        var result = PaymentScenarios.Apply(payment, paymentEvent);

        Assert.Equal(TransitionStatus.AlreadyFinal, result.Status);
        Assert.Equal(state, payment.Status);
    }

    // Hard case 6 at the domain level: the same biller answer arrives twice.

    [Fact]
    public void Completed_DuplicateBillerSuccess_IsIgnored_AndPaymentStaysCompleted()
    {
        var payment = PaymentScenarios.Reach(PaymentStatus.SentToBiller);
        payment.ApplyBillerSuccess(PaymentScenarios.T0);

        var duplicate = payment.ApplyBillerSuccess(PaymentScenarios.T0);

        Assert.Equal(TransitionStatus.AlreadyFinal, duplicate.Status);
        Assert.Equal(PaymentStatus.Completed, payment.Status);
    }

    [Fact]
    public void Completed_LateBillerRefusal_IsIgnored_AndPaymentStaysCompleted()
    {
        var payment = PaymentScenarios.Reach(PaymentStatus.Completed);

        var late = payment.ApplyBillerRefusal("Late refusal", PaymentScenarios.T0);

        Assert.Equal(TransitionStatus.AlreadyFinal, late.Status);
        Assert.Equal(PaymentStatus.Completed, payment.Status);
    }
}