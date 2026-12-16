namespace PayLink.Application.Fraud;

/// <summary>Rule 2: the service (and its biller) must be active.</summary>
public sealed class ServiceActiveRule : FraudRuleBase
{
    private readonly IServiceStatusPort _services;

    public ServiceActiveRule(IServiceStatusPort services)
    {
        _services = services;
    }

    protected override async Task<FraudCheckResult> EvaluateAsync(FraudContext context, CancellationToken ct)
    {
        bool active = await _services.IsServiceActiveAsync(context.ServiceId, ct);
        if (!active)
        {
            return FraudCheckResult.Reject(RejectionReason.ServiceInactive, $"Service {context.ServiceId} is not active.");
        }

        return FraudCheckResult.Pass();
    }
}