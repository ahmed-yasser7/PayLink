using PayLink.Application.Notifications;
using PayLink.Domain.Notifications;

namespace PayLink.UnitTests.Notifications;

public class NotificationSenderTests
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
    public void Send_WhenTheChannelWorks_IsSentAfterOneAttempt()
    {
        var channel = new FakeChannel(failuresBeforeSuccess: 0);
        var notification = CreateNotification();

        new NotificationSender(channel, MaxRetries).Send(notification);

        Assert.Equal(NotificationStatus.Sent, notification.Status);
        Assert.Equal(1, channel.Calls);
    }

    [Fact]
    public void Send_WhenTheChannelFailsOnceThenWorks_IsSentAfterTwoAttempts()
    {
        var channel = new FakeChannel(failuresBeforeSuccess: 1);
        var notification = CreateNotification();

        new NotificationSender(channel, MaxRetries).Send(notification);

        Assert.Equal(NotificationStatus.Sent, notification.Status);
        Assert.Equal(2, channel.Calls);
    }

    [Fact]
    public void Send_WhenTheChannelIsAlwaysDown_IsUndeliveredAfterFourAttempts()
    {
        var channel = new FakeChannel(failuresBeforeSuccess: int.MaxValue);
        var notification = CreateNotification();

        new NotificationSender(channel, MaxRetries).Send(notification);

        Assert.Equal(NotificationStatus.Undelivered, notification.Status);
        Assert.Equal(4, channel.Calls);
    }

    // A fake provider for tests: fails a set number of times, then succeeds.
    private class FakeChannel : INotificationChannelAdapter
    {
        private readonly int _failuresBeforeSuccess;

        public int Calls { get; private set; }

        public FakeChannel(int failuresBeforeSuccess)
        {
            _failuresBeforeSuccess = failuresBeforeSuccess;
        }

        public DeliveryResult Send(Notification notification)
        {
            Calls++;

            return Calls <= _failuresBeforeSuccess
                ? new DeliveryResult(false, "provider down")
                : new DeliveryResult(true);
        }
    }
}