using Microsoft.Extensions.Options;

using PayLink.Application.Configuration;
using PayLink.Domain.Common;

namespace PayLink.Application.Fraud;

/// <summary>Rule 5: the BILL amount must be between MinPaymentEgp and MaxPaymentEgp.</summary>
public sealed class AmountRangeRule : FraudRuleBase
{
    private readonly IOptionsMonitor<PayLinkOptions> _options;

    public AmountRangeRule(IOptionsMonitor<PayLinkOptions> options)
    {
        _options = options;
    }

    protected override Task<FraudCheckResult> EvaluateAsync(FraudContext context, CancellationToken ct)
    {
        LimitsOptions limits = _options.CurrentValue.Limits;
        Money min = Money.Egp(limits.MinPaymentEgp);
        Money max = Money.Egp(limits.MaxPaymentEgp);

        if (context.BillAmount < min)
        {
            return Task.FromResult(FraudCheckResult.Reject(
                RejectionReason.BelowMinimumAmount,
                $"Bill amount {context.BillAmount} is below the minimum of {min}."));
        }

        if (context.BillAmount > max)
        {
            return Task.FromResult(FraudCheckResult.Reject(
                RejectionReason.AboveMaximumAmount,
                $"Bill amount {context.BillAmount} is above the maximum of {max}."));
        }

        return Task.FromResult(FraudCheckResult.Pass());
    }
}