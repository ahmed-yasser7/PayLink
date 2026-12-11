using PayLink.Domain.Common;

namespace PayLink.Application.Fraud;

/// <summary>
/// One link in the fraud-check chain (Chain of Responsibility). Owned and implemented by B.
/// A rule checks one thing. If it passes, it hands the context to the next rule; if it fails,
/// it stops the chain and returns the rejection. The orchestrator holds only the FIRST rule.
///
/// Rules (in this order, as in the sequence diagram):
///   1 account not blocked   2 service active   3 daily limit on TOTAL (bill + fee)
///   4 velocity: max 5 payments in 60 s   5 single payment 5..10,000 EGP on the BILL amount
/// Limits and windows come from configuration, never from code.
/// A rule reads whatever else it needs (today's total, recent payment count, block status)
/// through its own ports; the context carries only the facts of the request.
/// The velocity rule also blocks the account for 10 minutes when it trips (FR-19).
/// </summary>
public interface IFraudRule
{
    /// <summary>Appends the next rule and returns it, so a chain can be built fluently.</summary>
    IFraudRule SetNext(IFraudRule next);

    Task<FraudCheckResult> CheckAsync(FraudContext context, CancellationToken ct = default);
}

/// <param name="At">Time of the check; passed in so tests control the clock (velocity and daily windows).</param>
public sealed record FraudContext(
    long CustomerUserId,
    long ServiceId,
    Money BillAmount,
    Money TotalAmount,
    DateTimeOffset At);

public enum RejectionReason
{
    AccountBlocked,
    ServiceInactive,
    DailyLimitExceeded,
    VelocityExceeded,
    BelowMinimumAmount,
    AboveMaximumAmount
}

/// <param name="Reason">Null when Passed. Mapped to a clear customer message (FR-18).</param>
/// <param name="Detail">Human-readable detail, e.g. the limit that was exceeded. For the audit log and support.</param>
public sealed record FraudCheckResult(bool Passed, RejectionReason? Reason, string? Detail)
{
    public static FraudCheckResult Pass() => new(true, null, null);
    public static FraudCheckResult Reject(RejectionReason reason, string detail) => new(false, reason, detail);
}
