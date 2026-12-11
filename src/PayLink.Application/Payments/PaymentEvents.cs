using PayLink.Domain.Payments;
using PayLink.Domain.Common;
namespace PayLink.Application.Events;

/// <summary>
/// Events are announcements of something that ALREADY happened (ADR-002).
/// Rules:
///  - Published only AFTER the state change is committed.
///  - Consumers (Notifications, Audit, Reconciliation) must be idempotent: the same EventId can arrive twice
///    (broker redelivery). Consumers remember processed EventIds and ignore repeats.
///  - A consumer failure never rolls back or blocks the payment.
///  - Events never carry passwords or full personal data.
/// </summary>
public interface IDomainEvent
{
    Guid EventId { get; }
    DateTimeOffset OccurredAt { get; }
}

/// <summary>
/// Published on EVERY payment state change. Consumers filter on ToStatus, for example:
///   Notifications: Completed -> receipt; Failed/Refunded/Rejected -> failure message with FailureReason;
///                  Unknown -> "being processed" message.
/// </summary>
/// <param name="FromStatus">Null for the first state (Initiated).</param>
/// <param name="AgentUserId">Null when the customer paid directly.</param>
/// <param name="FailureReason">Customer-facing reason for Rejected/Failed/Refunded; null otherwise.</param>
public sealed record PaymentStateChanged(
    Guid EventId,
    DateTimeOffset OccurredAt,
    string PaymentReference,
    long PaymentId,
    long CustomerUserId,
    long? AgentUserId,
    long ServiceId,
    PaymentStatus? FromStatus,
    PaymentStatus ToStatus,
    Money BillAmount,
    Money Fee,
    Money Total,
    string? FailureReason) : IDomainEvent;

/// <summary>First an in-process implementation; later RabbitMQ for Notifications and Reconciliation (G8). Same interface.</summary>
public interface IEventPublisher
{
    Task PublishAsync<TEvent>(TEvent domainEvent, CancellationToken ct = default) where TEvent : IDomainEvent;
}

public interface IEventHandler<in TEvent> where TEvent : IDomainEvent
{
    Task HandleAsync(TEvent domainEvent, CancellationToken ct = default);
}
