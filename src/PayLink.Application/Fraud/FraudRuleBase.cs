namespace PayLink.Application.Fraud;

/// <summary>
/// Shared chain mechanics (Chain of Responsibility): SetNext, run this rule, stop on failure,
/// otherwise hand the context to the next rule. A concrete rule only implements EvaluateAsync.
/// </summary>
public abstract class FraudRuleBase : IFraudRule
{
    private IFraudRule? _next;

    public IFraudRule SetNext(IFraudRule next)
    {
        _next = next;
        return next;
    }

    public async Task<FraudCheckResult> CheckAsync(FraudContext context, CancellationToken ct = default)
    {
        FraudCheckResult result = await EvaluateAsync(context, ct);
        if (!result.Passed || _next is null)
        {
            return result;
        }

        return await _next.CheckAsync(context, ct);
    }

    /// <summary>Checks only this rule's own condition. Never calls the next rule.</summary>
    protected abstract Task<FraudCheckResult> EvaluateAsync(FraudContext context, CancellationToken ct);
}