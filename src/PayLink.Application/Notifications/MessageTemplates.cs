using System.Globalization;

using PayLink.Domain.Notifications;

namespace PayLink.Application.Notifications;

public static class MessageTemplates
{
    public static string Completed(PaymentCompletedEvent e)
    {
        var total = e.TotalAmount.ToString("0.00", CultureInfo.InvariantCulture);
        return $"Your payment {e.PaymentReference} of {total} EGP was completed.";
    }

    public static string Failed(PaymentFailedEvent e)
    {
        return $"Your payment {e.PaymentReference} was not completed: {e.Reason}. " +
               "Any money held for it will be returned to your wallet.";
    }
}