using PayLink.Domain.Notifications;

namespace PayLink.Application.Notifications;

public class NotificationObserver : IPaymentEventObserver
{
    private readonly NotificationSender _smsSender;
    private readonly NotificationSender _pushSender;

    public NotificationObserver(NotificationSender smsSender, NotificationSender pushSender)
    {
        _smsSender = smsSender;
        _pushSender = pushSender;
    }

    public void OnEvent(DomainEvent domainEvent)
    {
        switch (domainEvent)
        {
            case PaymentCompletedEvent completed:
                Notify(completed.PaymentId, completed.CustomerPhone, MessageTemplates.Completed(completed));
                break;

            case PaymentFailedEvent failed:
                Notify(failed.PaymentId, failed.CustomerPhone, MessageTemplates.Failed(failed));
                break;
        }
    }

    private void Notify(Guid paymentId, string recipient, string message)
    {
        Deliver(_smsSender, NotificationChannel.Sms, paymentId, recipient, message);
        Deliver(_pushSender, NotificationChannel.Push, paymentId, recipient, message);
    }

    private static void Deliver(NotificationSender sender, NotificationChannel channel,
        Guid paymentId, string recipient, string message)
    {
        var notification = new Notification
        {
            PaymentId = paymentId,
            Channel = channel,
            Recipient = recipient,
            Message = message
        };

        sender.Send(notification);
    }
}