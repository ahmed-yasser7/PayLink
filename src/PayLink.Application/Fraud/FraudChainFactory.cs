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
        IOptionsMonitor<PayLinkOptions> options) => throw new NotImplementedException();
}