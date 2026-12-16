using PayLink.Domain.Common;
using PayLink.Domain.Payments;

namespace PayLink.Domain.Tests;

/// <summary>The 7 events a Payment accepts, so a test can name an event as data.</summary>
public enum PaymentEvent
{
    ApproveAndHoldFunds,
    Reject,
    SendToBiller,
    ApplyBillerSuccess,
    ApplyBillerRefusal,
    MarkUnknown,
    MarkRefunded
}

/// <summary>Shared by the Group 2 to 5 payment tests: build a payment in any state and fire any event.</summary>
internal static class PaymentScenarios
{
    public static readonly DateTimeOffset T0 = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);

    public static Payment NewPayment() =>
        Payment.Create("PL-0001", 1L, "ELECTROCO", "idem-PL-0001", Money.Egp(350m), Money.Egp(2.50m), T0);

    /// <summary>Walks a new payment along the legal path to the requested state.</summary>
    public static Payment Reach(PaymentStatus target)
    {
        var p = NewPayment();
        switch (target)
        {
            case PaymentStatus.Initiated:
                break;
            case PaymentStatus.Rejected:
                p.Reject("Daily limit exceeded", T0);
                break;
            case PaymentStatus.FundsHeld:
                p.ApproveAndHoldFunds(T0);
                break;
            case PaymentStatus.SentToBiller:
                p.ApproveAndHoldFunds(T0);
                p.SendToBiller(T0);
                break;
            case PaymentStatus.Completed:
                p.ApproveAndHoldFunds(T0);
                p.SendToBiller(T0);
                p.ApplyBillerSuccess(T0);
                break;
            case PaymentStatus.Unknown:
                p.ApproveAndHoldFunds(T0);
                p.SendToBiller(T0);
                p.MarkUnknown(T0);
                break;
            case PaymentStatus.Failed:
                p.ApproveAndHoldFunds(T0);
                p.SendToBiller(T0);
                p.ApplyBillerRefusal("Biller refused", T0);
                break;
            case PaymentStatus.Refunded:
                p.ApproveAndHoldFunds(T0);
                p.SendToBiller(T0);
                p.ApplyBillerRefusal("Biller refused", T0);
                p.MarkRefunded(T0);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(target));
        }

        // Safety net: if the legal path above is wrong, fail loudly instead of testing the wrong state.
        if (p.Status != target)
            throw new InvalidOperationException($"Scenario setup reached {p.Status}, expected {target}.");

        return p;
    }

    public static TransitionResult Apply(Payment payment, PaymentEvent paymentEvent) => paymentEvent switch
    {
        PaymentEvent.ApproveAndHoldFunds => payment.ApproveAndHoldFunds(T0),
        PaymentEvent.Reject => payment.Reject("Test reason", T0),
        PaymentEvent.SendToBiller => payment.SendToBiller(T0),
        PaymentEvent.ApplyBillerSuccess => payment.ApplyBillerSuccess(T0),
        PaymentEvent.ApplyBillerRefusal => payment.ApplyBillerRefusal("Test reason", T0),
        PaymentEvent.MarkUnknown => payment.MarkUnknown(T0),
        PaymentEvent.MarkRefunded => payment.MarkRefunded(T0),
        _ => throw new ArgumentOutOfRangeException(nameof(paymentEvent))
    };
}