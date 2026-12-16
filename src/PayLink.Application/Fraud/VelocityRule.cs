using Microsoft.Extensions.Options;

using PayLink.Application.Configuration;

namespace PayLink.Application.Fraud;

/// <summary>Rule 4: more than MaxPayments in WindowSeconds is rejected and blocks the account for BlockMinutes.</summary>
public sealed class VelocityRule : FraudRuleBase
{
    /// <summary>TODO(C): replace with the real system actor id once Accounts defines it.</summary>
    public const long SystemActorUserId = 0;

    private readonly IPaymentHistoryPort _history;
    private readonly IAccountBlockPort _blocks;
    private readonly IOptionsMonitor<PayLinkOptions> _options;

    public VelocityRule(IPaymentHistoryPort history, IAccountBlockPort blocks, IOptionsMonitor<PayLinkOptions> options)
    {
        _history = history;
        _blocks = blocks;
        _options = options;
    }

    protected override Task<FraudCheckResult> EvaluateAsync(FraudContext context, CancellationToken ct) =>
        throw new NotImplementedException();
}