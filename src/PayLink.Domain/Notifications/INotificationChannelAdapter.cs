namespace PayLink.Domain.Notifications;

public record DeliveryResult(bool Success, string? Error = null);

public interface INotificationChannelAdapter
{
    DeliveryResult Send(Notification notification);
}