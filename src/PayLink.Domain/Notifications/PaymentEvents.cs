namespace PayLink.Domain.Notifications;

public record PaymentCompletedEvent(
    string PaymentReference,
    DateTimeOffset OccurredAt,
    Guid PaymentId,
    string CustomerPhone,
    decimal TotalAmount) : DomainEvent(PaymentReference, OccurredAt);

public record PaymentFailedEvent(
    string PaymentReference,
    DateTimeOffset OccurredAt,
    Guid PaymentId,
    string CustomerPhone,
    string Reason) : DomainEvent(PaymentReference, OccurredAt);