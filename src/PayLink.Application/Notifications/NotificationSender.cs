using PayLink.Domain.Notifications;

namespace PayLink.Application.Notifications;

public class NotificationSender
{
    private readonly INotificationChannelAdapter _channel;
    private readonly int _maxRetries;

    public NotificationSender(INotificationChannelAdapter channel, int maxRetries)
    {
        _channel = channel;
        _maxRetries = maxRetries;
    }

    public void Send(Notification notification)
    {
        while (notification.Status == NotificationStatus.Pending)
        {
            var result = _channel.Send(notification);

            if (result.Success)
                notification.MarkSent();
            else
                notification.RecordFailedAttempt(_maxRetries);
        }
    }
}