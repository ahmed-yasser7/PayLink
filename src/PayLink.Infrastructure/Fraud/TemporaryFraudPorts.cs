using Microsoft.Extensions.Logging;

using PayLink.Application.Fraud;
using PayLink.Domain.Common;
using PayLink.Domain.Wallets;

namespace PayLink.Infrastructure.Fraud;

// TEMPORARY stand-ins so the application starts and the fraud chain can be wired before the real
// implementations exist. Delete each class when its real implementation is registered.

/// <summary>TODO(C): replace with the Accounts implementation (account_block table + audit record).</summary>
internal sealed class StandInAccountBlockPort : IAccountBlockPort
{
    private readonly ILogger<StandInAccountBlockPort> _logger;

    public StandInAccountBlockPort(ILogger<StandInAccountBlockPort> logger)
    {
        _logger = logger;
    }

    public Task<bool> IsBlockedAsync(long userId, DateTimeOffset at, CancellationToken ct = default) =>
        Task.FromResult(false);

    public Task BlockAsync(long userId, DateTimeOffset until, string reason, long actorUserId, CancellationToken ct = default)
    {
        _logger.LogWarning("TODO(C): stand-in block NOT stored. User {UserId} until {Until}. Reason: {Reason}", userId, until, reason);
        return Task.CompletedTask;
    }
}

/// <summary>Fallback only: AddAccounts registers AccountVerificationLevelPort (customer_profile), which replaces this.</summary>
internal sealed class StandInVerificationLevelPort : IVerificationLevelPort
{
    public Task<VerificationLevel> GetVerificationLevelAsync(long customerUserId, CancellationToken ct = default) =>
        Task.FromResult(VerificationLevel.Basic);
}

/// <summary>TODO(C): replace with the Biller Catalog implementation (service and biller is_active).</summary>
internal sealed class StandInServiceStatusPort : IServiceStatusPort
{
    public Task<bool> IsServiceActiveAsync(long serviceId, CancellationToken ct = default) =>
        Task.FromResult(true);
}

/// <summary>TODO(B): replace with queries on the payment table once payment persistence exists.
/// Until then the daily limit and velocity rules see no history, so they never trigger in the running app.</summary>
internal sealed class StandInPaymentHistoryPort : IPaymentHistoryPort
{
    public Task<Money> SumCommittedTotalSinceAsync(long customerUserId, DateTimeOffset since, CancellationToken ct = default) =>
        Task.FromResult(Money.Zero);

    public Task<int> CountAttemptsSinceAsync(long customerUserId, DateTimeOffset since, CancellationToken ct = default) =>
        Task.FromResult(0);
}