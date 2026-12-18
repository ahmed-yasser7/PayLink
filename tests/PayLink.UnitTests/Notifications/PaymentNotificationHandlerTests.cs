using PayLink.Application.Events;
using PayLink.Application.Notifications;
using PayLink.Domain.Common;
using PayLink.Domain.Notifications;
using PayLink.Domain.Payments;

namespace PayLink.UnitTests.Notifications;

public class PaymentNotificationHandlerTests
{
    private const int MaxRetries = 3;
    private const long CustomerUserId = 7;
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeContacts _contacts = new();

    private PaymentNotificationHandler CreateHandler(RecordingChannel sms, RecordingChannel push) =>
        new(new NotificationSender(sms, MaxRetries), new NotificationSender(push, MaxRetries), _contacts);

    private static PaymentStateChanged EventFor(PaymentStatus to, string? reason = null, Guid? eventId = null) =>
        new(EventId: eventId ?? Guid.NewGuid(),
            OccurredAt: Now,
            PaymentReference: "PAY-001",
            PaymentId: 42,
            CustomerUserId: CustomerUserId,
            AgentUserId: null,
            ServiceId: 10,
            FromStatus: PaymentStatus.SentToBiller,
            ToStatus: to,
            BillAmount: Money.Egp(350m),
            Fee: Money.Egp(2.50m),
            Total: Money.Egp(352.50m),
            FailureReason: reason);

    [Fact]
    public async Task Completed_SendsAReceiptBySmsAndPush()
    {
        var sms = new RecordingChannel(isDown: false);
        var push = new RecordingChannel(isDown: false);

        await CreateHandler(sms, push).HandleAsync(EventFor(PaymentStatus.Completed));

        var text = Assert.Single(sms.Received);
        Assert.Single(push.Received);
        Assert.Equal("+20100000000", text.Recipient);
        Assert.Contains("PAY-001", text.Message);
        Assert.Contains("352.50 EGP", text.Message);
        Assert.Equal(NotificationStatus.Sent, text.Status);
    }

    [Fact]
    public async Task Rejected_TellsTheReasonAndThatNoMoneyWasTaken()
    {
        var sms = new RecordingChannel(isDown: false);
        var push = new RecordingChannel(isDown: false);
        var reason = "Daily limit of 5,000 EGP exceeded";

        await CreateHandler(sms, push).HandleAsync(EventFor(PaymentStatus.Rejected, reason));

        var message = Assert.Single(sms.Received).Message;
        Assert.Contains(reason, message);
        Assert.Contains("No money was taken", message);
    }

    [Fact]
    public async Task Unknown_SaysThePaymentIsBeingProcessed()
    {
        var sms = new RecordingChannel(isDown: false);
        var push = new RecordingChannel(isDown: false);

        await CreateHandler(sms, push).HandleAsync(EventFor(PaymentStatus.Unknown));

        Assert.Contains("being processed", Assert.Single(sms.Received).Message);
    }

    [Fact]
    public async Task AnInternalState_SendsNothing()
    {
        var sms = new RecordingChannel(isDown: false);
        var push = new RecordingChannel(isDown: false);

        await CreateHandler(sms, push).HandleAsync(EventFor(PaymentStatus.FundsHeld));

        Assert.Empty(sms.Received);
        Assert.Empty(push.Received);
    }
    [Fact]
    public async Task Failed_SendsNothingBecauseRefundedFollowsWithTheOutcome()
    {
        var sms = new RecordingChannel(isDown: false);
        var push = new RecordingChannel(isDown: false);

        await CreateHandler(sms, push).HandleAsync(EventFor(PaymentStatus.Failed, reason: "biller refused"));

        Assert.Empty(sms.Received);
        Assert.Empty(push.Received);
    }

    [Fact]
    public async Task TheSameEventTwice_IsHandledOnce()
    {
        var sms = new RecordingChannel(isDown: false);
        var push = new RecordingChannel(isDown: false);
        var handler = CreateHandler(sms, push);
        var completed = EventFor(PaymentStatus.Completed);

        await handler.HandleAsync(completed);
        await handler.HandleAsync(completed);

        Assert.Single(sms.Received);
        Assert.Single(push.Received);
    }

    [Fact]
    public async Task ACustomerWithoutAPhone_GetsOnlyAPush()
    {
        _contacts.Phone = null;
        var sms = new RecordingChannel(isDown: false);
        var push = new RecordingChannel(isDown: false);

        await CreateHandler(sms, push).HandleAsync(EventFor(PaymentStatus.Completed));

        Assert.Empty(sms.Received);
        Assert.Single(push.Received);
    }

    // Hard case #5: the SMS provider is down when a payment completes.
    [Fact]
    public async Task WhenTheSmsProviderIsDown_SmsEndsUndeliveredAndPushStillArrives()
    {
        var sms = new RecordingChannel(isDown: true);
        var push = new RecordingChannel(isDown: false);

        await CreateHandler(sms, push).HandleAsync(EventFor(PaymentStatus.Completed));

        var text = Assert.Single(sms.Received);
        Assert.Equal(NotificationStatus.Undelivered, text.Status);
        Assert.Equal(4, text.AttemptCount);
        Assert.Equal(NotificationStatus.Sent, Assert.Single(push.Received).Status);
    }

    private class FakeContacts : ICustomerContactPort
    {
        public string? Phone { get; set; } = "+20100000000";

        public Task<string?> GetPhoneAsync(long customerUserId, CancellationToken ct = default)
        {
            return Task.FromResult(Phone);
        }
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