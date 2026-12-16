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

    protected override async Task<FraudCheckResult> EvaluateAsync(FraudContext context, CancellationToken ct)
    {
        VelocityOptions velocity = _options.CurrentValue.Velocity;
        DateTimeOffset windowStart = context.At.AddSeconds(-velocity.WindowSeconds);

        // Earlier attempts in the window. This payment is attempt number (attempts + 1),
        // so it is allowed while attempts < MaxPayments ("more than 5" is blocked).
        int attempts = await _history.CountAttemptsSinceAsync(context.CustomerUserId, windowStart, ct);
        if (attempts < velocity.MaxPayments)
        {
            return FraudCheckResult.Pass();
        }

        string detail = $"More than {velocity.MaxPayments} payments in {velocity.WindowSeconds} seconds; " +
                        $"account blocked for {velocity.BlockMinutes} minutes.";
        await _blocks.BlockAsync(
            context.CustomerUserId,
            context.At.AddMinutes(velocity.BlockMinutes),
            detail,
            SystemActorUserId,
            ct);

        return FraudCheckResult.Reject(RejectionReason.VelocityExceeded, detail);
    }
}