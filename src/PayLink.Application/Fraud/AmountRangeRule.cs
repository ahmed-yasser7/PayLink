using Microsoft.Extensions.Options;

using PayLink.Application.Configuration;

namespace PayLink.Application.Fraud;

/// <summary>Rule 5: the BILL amount must be between MinPaymentEgp and MaxPaymentEgp.</summary>
public sealed class AmountRangeRule : FraudRuleBase
{
    private readonly IOptionsMonitor<PayLinkOptions> _options;

    public AmountRangeRule(IOptionsMonitor<PayLinkOptions> options)
    {
        _options = options;
    }

    protected override Task<FraudCheckResult> EvaluateAsync(FraudContext context, CancellationToken ct) =>
        throw new NotImplementedException();
}