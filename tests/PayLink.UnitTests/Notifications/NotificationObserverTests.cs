using PayLink.Application.Notifications;
using PayLink.Domain.Notifications;

namespace PayLink.UnitTests.Notifications;

public class NotificationObserverTests
{
    private const int MaxRetries = 3;
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private static PaymentCompletedEvent CompletedEvent() =>
        new("PAY-001", Now, Guid.NewGuid(), "+20100000000", 352.50m);

    private static PaymentFailedEvent FailedEvent(string reason) =>
        new("PAY-002", Now, Guid.NewGuid(), "+20100000000", reason);

    private record OtherEvent() : DomainEvent("PAY-999", DateTimeOffset.UtcNow);

    private static NotificationObserver CreateObserver(RecordingChannel sms, RecordingChannel push) =>
        new(new NotificationSender(sms, MaxRetries), new NotificationSender(push, MaxRetries));

    [Fact]
    public void OnEvent_PaymentCompleted_SendsSmsAndPush()
    {
        var sms = new RecordingChannel(isDown: false);
        var push = new RecordingChannel(isDown: false);

        CreateObserver(sms, push).OnEvent(CompletedEvent());

        var smsNotification = Assert.Single(sms.Received);
        var pushNotification = Assert.Single(push.Received);
        Assert.Equal(NotificationStatus.Sent, smsNotification.Status);
        Assert.Equal(NotificationStatus.Sent, pushNotification.Status);
        Assert.Equal("+20100000000", smsNotification.Recipient);
        Assert.Contains("PAY-001", smsNotification.Message);
        Assert.Contains("352.50", smsNotification.Message);
    }

    [Fact]
    public void OnEvent_PaymentFailed_TellsTheCustomerTheReason()
    {
        var sms = new RecordingChannel(isDown: false);
        var push = new RecordingChannel(isDown: false);
        var reason = "the biller rejected the payment (invalid meter number)";

        CreateObserver(sms, push).OnEvent(FailedEvent(reason));

        Assert.Contains(reason, Assert.Single(sms.Received).Message);
        Assert.Contains(reason, Assert.Single(push.Received).Message);
    }

    [Fact]
    public void OnEvent_UnrelatedEvent_SendsNothing()
    {
        var sms = new RecordingChannel(isDown: false);
        var push = new RecordingChannel(isDown: false);

        CreateObserver(sms, push).OnEvent(new OtherEvent());

        Assert.Empty(sms.Received);
        Assert.Empty(push.Received);
    }

    // Hard case #5, notification part: the SMS provider is down.
    [Fact]
    public void Publish_WhenTheSmsProviderIsDown_SmsEndsUndeliveredAndPushStillWorks()
    {
        var sms = new RecordingChannel(isDown: true);
        var push = new RecordingChannel(isDown: false);
        var publisher = new DomainEventPublisher();
        publisher.Subscribe(CreateObserver(sms, push));

        publisher.Publish(CompletedEvent());

        var smsNotification = Assert.Single(sms.Received);
        Assert.Equal(NotificationStatus.Undelivered, smsNotification.Status);
        Assert.Equal(4, smsNotification.AttemptCount);
        Assert.Equal(NotificationStatus.Sent, Assert.Single(push.Received).Status);
    }

    // A fake provider: remembers every notification it was given, and can be "down".
    private class RecordingChannel : INotificationChannelAdapter
    {
        private readonly bool _isDown;

        public List<Notification> Received { get; } = new();

        public RecordingChannel(bool isDown)
        {
            _isDown = isDown;
        }

        public DeliveryResult Send(Notification notification)
        {
            if (!Received.Contains(notification))
                Received.Add(notification);

            return _isDown ? new DeliveryResult(false, "provider down") : new DeliveryResult(true);
        }
    }
}