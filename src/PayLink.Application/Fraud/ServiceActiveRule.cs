namespace PayLink.Application.Fraud;

/// <summary>Rule 2: the service (and its biller) must be active.</summary>
public sealed class ServiceActiveRule : FraudRuleBase
{
    private readonly IServiceStatusPort _services;

    public ServiceActiveRule(IServiceStatusPort services)
    {
        _services = services;
    }

    protected override Task<FraudCheckResult> EvaluateAsync(FraudContext context, CancellationToken ct) =>
        throw new NotImplementedException();
}