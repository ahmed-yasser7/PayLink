namespace PayLink.Domain.Notifications;

public abstract record DomainEvent(string PaymentReference, DateTimeOffset OccurredAt);
