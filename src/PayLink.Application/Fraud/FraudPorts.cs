using PayLink.Domain.Common;
using PayLink.Domain.Wallets;

namespace PayLink.Application.Fraud;

/// <summary>Owned by Accounts (teammate C). Implements the account block table and audit.</summary>
public interface IAccountBlockPort
{
    /// <summary>True when an active block covers <paramref name="at"/> (respects is_active and blocked_until).</summary>
    Task<bool> IsBlockedAsync(long userId, DateTimeOffset at, CancellationToken ct = default);

    /// <summary>Blocks the account until the given time. Must write the audit record in the same transaction.</summary>
    Task BlockAsync(long userId, DateTimeOffset until, string reason, long actorUserId, CancellationToken ct = default);
}

/// <summary>Owned by Accounts (teammate C).</summary>
public interface IVerificationLevelPort
{
    Task<VerificationLevel> GetVerificationLevelAsync(long customerUserId, CancellationToken ct = default);
}

/// <summary>Owned by Biller Catalog (teammate C). False when the service OR its biller is disabled.</summary>
public interface IServiceStatusPort
{
    Task<bool> IsServiceActiveAsync(long serviceId, CancellationToken ct = default);
}

/// <summary>Owned by Payment Processing (B). Queries on the payment table.</summary>
public interface IPaymentHistoryPort
{
    /// <summary>
    /// Sum of TOTAL for the customer's payments created at or after <paramref name="since"/> that are
    /// Completed, Unknown, FundsHeld or SentToBiller. The payment being checked is excluded.
    /// </summary>
    Task<Money> SumCommittedTotalSinceAsync(long customerUserId, DateTimeOffset since, CancellationToken ct = default);

    /// <summary>
    /// Number of the customer's payments created at or after <paramref name="since"/> that passed rules 1 to 3
    /// (not rejected for AccountBlocked, ServiceInactive or DailyLimitExceeded). The payment being checked is excluded.
    /// </summary>
    Task<int> CountAttemptsSinceAsync(long customerUserId, DateTimeOffset since, CancellationToken ct = default);
}