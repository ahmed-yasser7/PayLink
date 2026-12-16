using Microsoft.Extensions.Options;

using PayLink.Application.Configuration;

namespace PayLink.Application.Fraud;

/// <summary>Rule 3: today's committed total plus this TOTAL (bill + fee) must not exceed the daily limit.</summary>
public sealed class DailyLimitRule : FraudRuleBase
{
    private readonly IVerificationLevelPort _levels;
    private readonly IPaymentHistoryPort _history;
    private readonly IOptionsMonitor<PayLinkOptions> _options;

    public DailyLimitRule(IVerificationLevelPort levels, IPaymentHistoryPort history, IOptionsMonitor<PayLinkOptions> options)
    {
        _levels = levels;
        _history = history;
        _options = options;
    }

    protected override Task<FraudCheckResult> EvaluateAsync(FraudContext context, CancellationToken ct) =>
        throw new NotImplementedException();
}