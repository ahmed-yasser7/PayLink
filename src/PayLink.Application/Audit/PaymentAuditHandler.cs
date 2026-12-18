using PayLink.Application.Events;

namespace PayLink.Application.Audit;

// Observer: writes one audit entry for every payment state change.
public sealed class PaymentAuditHandler : IEventHandler<PaymentStateChanged>
{
    private readonly IAuditLog _auditLog;

    public PaymentAuditHandler(IAuditLog auditLog)
    {
        _auditLog = auditLog;
    }

    public Task HandleAsync(PaymentStateChanged e, CancellationToken ct = default)
    {
        _auditLog.Write(new AuditEntry(
            At: e.OccurredAt,
            Actor: $"customer:{e.CustomerUserId}",
            Action: $"{e.FromStatus} -> {e.ToStatus}",
            Subject: e.PaymentReference,
            Reason: e.FailureReason ?? "normal flow"));

        return Task.CompletedTask;
    }
}