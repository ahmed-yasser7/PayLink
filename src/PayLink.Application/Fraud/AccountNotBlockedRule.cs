namespace PayLink.Application.Fraud;

/// <summary>Rule 1: the account must not be blocked.</summary>
public sealed class AccountNotBlockedRule : FraudRuleBase
{
    private readonly IAccountBlockPort _blocks;

    public AccountNotBlockedRule(IAccountBlockPort blocks)
    {
        _blocks = blocks;
    }

    protected override async Task<FraudCheckResult> EvaluateAsync(FraudContext context, CancellationToken ct)
    {
        bool blocked = await _blocks.IsBlockedAsync(context.CustomerUserId, context.At, ct);
        if (blocked)
        {
            return FraudCheckResult.Reject(RejectionReason.AccountBlocked, "The account is blocked.");
        }

        return FraudCheckResult.Pass();
    }
}