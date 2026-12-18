using PayLink.Application.Audit;
using PayLink.Application.Events;
using PayLink.Domain.Common;
using PayLink.Domain.Payments;

namespace PayLink.UnitTests.Audit;

public class PaymentAuditHandlerTests
{
    private sealed class RecordingAuditLog : IAuditLog
    {
        public List<AuditEntry> Entries { get; } = [];
        public void Write(AuditEntry entry) => Entries.Add(entry);
    }

    [Fact]
    public async Task A_state_change_is_audited_with_who_when_what_and_why()
    {
        var log = new RecordingAuditLog();
        var at = new DateTimeOffset(2026, 12, 18, 20, 0, 0, TimeSpan.Zero);
        var e = new PaymentStateChanged(
            EventId: Guid.NewGuid(), OccurredAt: at, PaymentReference: "PAY-001", PaymentId: 42,
            CustomerUserId: 7, AgentUserId: null, ServiceId: 10,
            FromStatus: PaymentStatus.SentToBiller, ToStatus: PaymentStatus.Failed,
            BillAmount: Money.Egp(100m), Fee: Money.Egp(2m), Total: Money.Egp(102m),
            FailureReason: "biller refused");

        await new PaymentAuditHandler(log).HandleAsync(e);

        var entry = Assert.Single(log.Entries);
        Assert.Equal(at, entry.At);
        Assert.Equal("customer:7", entry.Actor);
        Assert.Equal("SentToBiller -> Failed", entry.Action);
        Assert.Equal("PAY-001", entry.Subject);
        Assert.Equal("biller refused", entry.Reason);
    }
}