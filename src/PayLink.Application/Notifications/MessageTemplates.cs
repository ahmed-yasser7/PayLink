using PayLink.Application.Events;
using PayLink.Domain.Payments;

namespace PayLink.Application.Notifications;

public static class MessageTemplates
{
    // Returns null for states the customer is not told about.
    public static string? For(PaymentStateChanged e)
    {
        var reason = e.FailureReason ?? "no reason given";

        return e.ToStatus switch
        {
            PaymentStatus.Completed =>
                $"Your payment {e.PaymentReference} of {e.Total} was completed.",
            PaymentStatus.Unknown =>
                $"Your payment {e.PaymentReference} is being processed. We will let you know when it is confirmed.",
            PaymentStatus.Rejected =>
                $"Your payment {e.PaymentReference} was not accepted: {reason}. No money was taken.",
            PaymentStatus.Failed =>
                $"Your payment {e.PaymentReference} failed: {reason}. The held amount will be returned to your wallet.",
            PaymentStatus.Refunded =>
                $"Your payment {e.PaymentReference} was refunded: {reason}. The money is back in your wallet.",
            _ => null
        };
    }
}