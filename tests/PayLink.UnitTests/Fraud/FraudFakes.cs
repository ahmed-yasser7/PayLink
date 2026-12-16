using Microsoft.Extensions.Options;

using PayLink.Application.Configuration;
using PayLink.Application.Fraud;
using PayLink.Domain.Common;
using PayLink.Domain.Wallets;

namespace PayLink.Application.Tests;

internal sealed record BlockCall(long UserId, DateTimeOffset Until, string Reason, long ActorUserId);

internal sealed class FakeAccountBlocks : IAccountBlockPort
{
    public HashSet<long> Blocked { get; } = new();
    public List<BlockCall> BlockCalls { get; } = new();

    public Task<bool> IsBlockedAsync(long userId, DateTimeOffset at, CancellationToken ct = default) =>
        Task.FromResult(Blocked.Contains(userId));

    public Task BlockAsync(long userId, DateTimeOffset until, string reason, long actorUserId, CancellationToken ct = default)
    {
        BlockCalls.Add(new BlockCall(userId, until, reason, actorUserId));
        Blocked.Add(userId);
        return Task.CompletedTask;
    }
}

internal sealed class FakeVerificationLevels : IVerificationLevelPort
{
    private readonly Dictionary<long, VerificationLevel> _levels = new();

    public void Set(long userId, VerificationLevel level) => _levels[userId] = level;

    public Task<VerificationLevel> GetVerificationLevelAsync(long customerUserId, CancellationToken ct = default) =>
        Task.FromResult(_levels.GetValueOrDefault(customerUserId, VerificationLevel.Basic));
}

internal sealed class FakeServiceStatus : IServiceStatusPort
{
    public HashSet<long> Inactive { get; } = new();

    public Task<bool> IsServiceActiveAsync(long serviceId, CancellationToken ct = default) =>
        Task.FromResult(!Inactive.Contains(serviceId));
}

internal sealed class FakePaymentHistory : IPaymentHistoryPort
{
    public Money CommittedToday { get; set; } = Money.Zero;
    public int RecentAttempts { get; set; }
    public int SumCalls { get; private set; }
    public int CountCalls { get; private set; }
    public DateTimeOffset? LastSumSince { get; private set; }
    public DateTimeOffset? LastCountSince { get; private set; }

    public Task<Money> SumCommittedTotalSinceAsync(long customerUserId, DateTimeOffset since, CancellationToken ct = default)
    {
        SumCalls++;
        LastSumSince = since;
        return Task.FromResult(CommittedToday);
    }

    public Task<int> CountAttemptsSinceAsync(long customerUserId, DateTimeOffset since, CancellationToken ct = default)
    {
        CountCalls++;
        LastCountSince = since;
        return Task.FromResult(RecentAttempts);
    }
}

internal sealed class FixedOptionsMonitor<T> : IOptionsMonitor<T>
{
    private readonly T _value;

    public FixedOptionsMonitor(T value)
    {
        _value = value;
    }

    public T CurrentValue => _value;

    public T Get(string? name) => _value;

    public IDisposable? OnChange(Action<T, string?> listener) => null;
}

internal static class FraudTestData
{
    public static readonly DateTimeOffset T0 = new(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);

    public static FraudContext Context(long customerUserId = 1, long serviceId = 10, decimal bill = 350m, decimal fee = 2.50m, DateTimeOffset? at = null) =>
        new(customerUserId, serviceId, Money.Egp(bill), Money.Egp(bill + fee), at ?? T0);

    /// <summary>The values from the brief (section 2.6). Tests change them on the returned object.</summary>
    public static PayLinkOptions BriefOptions() => new()
    {
        Limits = new() { DailyLimitBasicEgp = 5000, DailyLimitVerifiedEgp = 30000, MinPaymentEgp = 5, MaxPaymentEgp = 10000 },
        Velocity = new() { MaxPayments = 5, WindowSeconds = 60, BlockMinutes = 10 }
    };

    public static IOptionsMonitor<PayLinkOptions> Monitor(PayLinkOptions options) => new FixedOptionsMonitor<PayLinkOptions>(options);
}