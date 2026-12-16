using Microsoft.Extensions.Options;

using PayLink.Application.Configuration;

namespace PayLink.Application.Fraud;

/// <summary>Factory pattern: builds the five rules in the fixed order and returns the FIRST rule.</summary>
public static class FraudChainFactory
{
    public static IFraudRule Create(
        IAccountBlockPort blocks,
        IVerificationLevelPort levels,
        IServiceStatusPort services,
        IPaymentHistoryPort history,
        IOptionsMonitor<PayLinkOptions> options)
    {
        var first = new AccountNotBlockedRule(blocks);

        first.SetNext(new ServiceActiveRule(services))
            .SetNext(new DailyLimitRule(levels, history, options))
            .SetNext(new VelocityRule(history, blocks, options))
            .SetNext(new AmountRangeRule(options));

        return first;
    }
}