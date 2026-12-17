namespace PayLink.Domain.Notifications;

public class Notification
{
    public long NotificationId { get; init; }
    public long PaymentId { get; init; }
    public NotificationChannel Channel { get; init; }
    public string Recipient { get; init; } = "";
    public string Message { get; init; } = "";
    public NotificationStatus Status { get; private set; } = NotificationStatus.Pending;
    public int AttemptCount { get; private set; }

    public void MarkSent()
    {
        AttemptCount++;
        Status = NotificationStatus.Sent;
    }

    public void RecordFailedAttempt(int maxRetries)
    {
        AttemptCount++;

        if (AttemptCount > maxRetries)
            Status = NotificationStatus.Undelivered;
    }
}