namespace PayLink.Application.Audit;

// One audit record: who did what, when, and why.
public sealed record AuditEntry(
    DateTimeOffset At,
    string Actor,
    string Action,
    string Subject,
    string Reason);

// Where audit records go. Application only knows this interface;
// Infrastructure decides how to store them.
public interface IAuditLog
{
    void Write(AuditEntry entry);
}