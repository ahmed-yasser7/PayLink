namespace PayLink.Application.Fraud;

/// <summary>Rule 1: the account must not be blocked.</summary>
public sealed class AccountNotBlockedRule : FraudRuleBase
{
    private readonly IAccountBlockPort _blocks;

    public AccountNotBlockedRule(IAccountBlockPort blocks)
    {
        _blocks = blocks;
    }

    protected override Task<FraudCheckResult> EvaluateAsync(FraudContext context, CancellationToken ct) =>
        throw new NotImplementedException();
}