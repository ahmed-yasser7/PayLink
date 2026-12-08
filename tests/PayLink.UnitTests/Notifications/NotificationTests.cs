using PayLink.Domain.Notifications;

namespace PayLink.UnitTests.Notifications;

public class NotificationTests
{
    private const int MaxRetries = 3;

    private static Notification CreateNotification() => new()
    {
        PaymentId = Guid.NewGuid(),
        Channel = NotificationChannel.Sms,
        Recipient = "+20100000000",
        Message = "Your payment was completed"
    };

    [Fact]
    public void NewNotification_IsPendingWithNoAttempts()
    {
        var notification = CreateNotification();

        Assert.Equal(NotificationStatus.Pending, notification.Status);
        Assert.Equal(0, notification.AttemptCount);
    }

    [Fact]
    public void MarkSent_SetsStatusToSent()
    {
        var notification = CreateNotification();

        notification.MarkSent();

        Assert.Equal(NotificationStatus.Sent, notification.Status);
        Assert.Equal(1, notification.AttemptCount);
    }

    [Fact]
    public void RecordFailedAttempt_WhileRetriesRemain_StaysPending()
    {
        var notification = CreateNotification();

        for (var i = 0; i < MaxRetries; i++)
            notification.RecordFailedAttempt(MaxRetries);

        Assert.Equal(NotificationStatus.Pending, notification.Status);
        Assert.Equal(3, notification.AttemptCount);
    }

    [Fact]
    public void RecordFailedAttempt_AfterTheLastRetry_IsUndelivered()
    {
        var notification = CreateNotification();

        for (var i = 0; i < MaxRetries + 1; i++)
            notification.RecordFailedAttempt(MaxRetries);

        Assert.Equal(NotificationStatus.Undelivered, notification.Status);
        Assert.Equal(4, notification.AttemptCount);
    }
}