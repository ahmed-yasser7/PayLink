namespace PayLink.Domain.Notifications;

public interface IPaymentEventObserver
{
    void OnEvent(DomainEvent domainEvent);
}