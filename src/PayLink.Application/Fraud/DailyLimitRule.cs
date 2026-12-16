using Microsoft.Extensions.Options;

using PayLink.Application.Configuration;
using PayLink.Domain.Common;
using PayLink.Domain.Wallets;

namespace PayLink.Application.Fraud;

/// <summary>Rule 3: today's committed total plus this TOTAL (bill + fee) must not exceed the daily limit.</summary>
public sealed class DailyLimitRule : FraudRuleBase
{
    private static readonly TimeZoneInfo Cairo = FindCairoTimeZone();

    private readonly IVerificationLevelPort _levels;
    private readonly IPaymentHistoryPort _history;
    private readonly IOptionsMonitor<PayLinkOptions> _options;

    public DailyLimitRule(IVerificationLevelPort levels, IPaymentHistoryPort history, IOptionsMonitor<PayLinkOptions> options)
    {
        _levels = levels;
        _history = history;
        _options = options;
    }

    protected override async Task<FraudCheckResult> EvaluateAsync(FraudContext context, CancellationToken ct)
    {
        LimitsOptions limits = _options.CurrentValue.Limits;
        VerificationLevel level = await _levels.GetVerificationLevelAsync(context.CustomerUserId, ct);
        Money limit = Money.Egp(level == VerificationLevel.Verified ? limits.DailyLimitVerifiedEgp : limits.DailyLimitBasicEgp);

        Money committed = await _history.SumCommittedTotalSinceAsync(context.CustomerUserId, StartOfCairoDay(context.At), ct);
        Money afterThisPayment = committed + context.TotalAmount;

        if (afterThisPayment > limit)
        {
            return FraudCheckResult.Reject(
                RejectionReason.DailyLimitExceeded,
                $"Daily limit {limit} exceeded: {committed} already used today + {context.TotalAmount} = {afterThisPayment}.");
        }

        return FraudCheckResult.Pass();
    }

    /// <summary>00:00 Cairo time of the Cairo calendar day that contains <paramref name="at"/>.</summary>
    private static DateTimeOffset StartOfCairoDay(DateTimeOffset at)
    {
        DateTime localMidnight = TimeZoneInfo.ConvertTime(at, Cairo).Date;
        return new DateTimeOffset(localMidnight, Cairo.GetUtcOffset(localMidnight));
    }

    private static TimeZoneInfo FindCairoTimeZone()
    {
        foreach (string id in new[] { "Africa/Cairo", "Egypt Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException)
            {
            }
            catch (InvalidTimeZoneException)
            {
            }
        }

        // No time zone database on this machine (slim Docker image without tzdata): fixed UTC+2.
        // Wrong by one hour during Egyptian summer time, so install tzdata in the runtime image.
        return TimeZoneInfo.CreateCustomTimeZone("Cairo", TimeSpan.FromHours(2), "Cairo", "Cairo");
    }
}