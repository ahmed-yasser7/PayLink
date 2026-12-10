using PayLink.Domain.Notifications;

namespace PayLink.UnitTests.Notifications;

public class DomainEventPublisherTests
{
    private record TestEvent() : DomainEvent("PAY-001", DateTimeOffset.UtcNow);

    private class RecordingObserver : IPaymentEventObserver
    {
        public List<DomainEvent> Received { get; } = new();

        public void OnEvent(DomainEvent domainEvent)
        {
            Received.Add(domainEvent);
        }
    }

    private class BrokenObserver : IPaymentEventObserver
    {
        public void OnEvent(DomainEvent domainEvent)
        {
            throw new InvalidOperationException("observer broke");
        }
    }

    [Fact]
    public void Publish_NotifiesEverySubscribedObserver()
    {
        var publisher = new DomainEventPublisher();
        var first = new RecordingObserver();
        var second = new RecordingObserver();
        publisher.Subscribe(first);
        publisher.Subscribe(second);

        publisher.Publish(new TestEvent());

        Assert.Single(first.Received);
        Assert.Single(second.Received);
    }

    [Fact]
    public void Publish_AfterUnsubscribe_DoesNotNotifyThatObserver()
    {
        var publisher = new DomainEventPublisher();
        var observer = new RecordingObserver();
        publisher.Subscribe(observer);
        publisher.Unsubscribe(observer);

        publisher.Publish(new TestEvent());

        Assert.Empty(observer.Received);
    }

    [Fact]
    public void Publish_WhenOneObserverThrows_StillNotifiesTheOthers()
    {
        var publisher = new DomainEventPublisher();
        var healthy = new RecordingObserver();
        publisher.Subscribe(new BrokenObserver());
        publisher.Subscribe(healthy);

        publisher.Publish(new TestEvent());

        Assert.Single(healthy.Received);
    }
}