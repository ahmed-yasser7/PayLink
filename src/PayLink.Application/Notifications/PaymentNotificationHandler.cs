using System.Collections.Concurrent;

using PayLink.Application.Events;
using PayLink.Domain.Notifications;

namespace PayLink.Application.Notifications;

public class PaymentNotificationHandler : IEventHandler<PaymentStateChanged>
{
    private readonly NotificationSender _smsSender;
    private readonly NotificationSender _pushSender;
    private readonly ICustomerContactPort _contacts;
    private readonly ConcurrentDictionary<Guid, bool> _handledEventIds = new();

    public PaymentNotificationHandler(NotificationSender smsSender, NotificationSender pushSender,
        ICustomerContactPort contacts)
    {
        _smsSender = smsSender;
        _pushSender = pushSender;
        _contacts = contacts;
    }

    public async Task HandleAsync(PaymentStateChanged e, CancellationToken ct = default)
    {
        if (!_handledEventIds.TryAdd(e.EventId, true))
            return;

        var message = MessageTemplates.For(e);

        if (message is null)
            return;

        var phone = await _contacts.GetPhoneAsync(e.CustomerUserId, ct);

        if (phone is not null)
            Deliver(_smsSender, NotificationChannel.Sms, e.PaymentId, phone, message);

        Deliver(_pushSender, NotificationChannel.Push, e.PaymentId, $"user:{e.CustomerUserId}", message);
    }

    private static void Deliver(NotificationSender sender, NotificationChannel channel,
        long paymentId, string recipient, string message)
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