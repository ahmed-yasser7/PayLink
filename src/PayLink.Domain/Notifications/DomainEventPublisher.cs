namespace PayLink.Domain.Notifications;

public class DomainEventPublisher
{
    private readonly List<IPaymentEventObserver> _observers = new();

    public void Subscribe(IPaymentEventObserver observer)
    {
        _observers.Add(observer);
    }

    public void Unsubscribe(IPaymentEventObserver observer)
    {
        _observers.Remove(observer);
    }

    public void Publish(DomainEvent domainEvent)
    {
        foreach (var observer in _observers.ToList())
        {
            try
            {
                observer.OnEvent(domainEvent);
            }
            catch (Exception)
            {
                // One broken observer must never stop the payment or the other observers.
            }
        }
    }
}