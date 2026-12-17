using PayLink.Application.Billers;
using PayLink.Domain.Common;
using PayLink.Domain.Fees;

namespace PayLink.Application.Fees;

public class FeeCalculator : IFeeCalculator
{
    private readonly IBillerCatalog _catalog;
    private readonly PricingStrategyFactory _factory;
    private readonly FeeOptions _options;

    public FeeCalculator(IBillerCatalog catalog, PricingStrategyFactory factory, FeeOptions options)
    {
        _catalog = catalog;
        _factory = factory;
        _options = options;
    }

    public async Task<Money> CalculateFeeAsync(long serviceId, Money billAmount, DateTimeOffset at,
        CancellationToken ct = default)
    {
        var service = await _catalog.GetServiceAsync(serviceId, ct)
            ?? throw new KeyNotFoundException($"Service {serviceId} was not found");

        var promotion = await _catalog.GetPromotionForBillerAsync(service.BillerId, ct);

        var strategy = _factory.ResolveStrategy(service, promotion, at);
        var fee = strategy.CalculateFee(new PricingContext(billAmount.Amount, service.ServiceType));

        return Money.Egp(fee);
    }

    public Money CalculateAgentCommission(Money fee)
    {
        return fee.Percent(_options.AgentCommissionRate);
    }
}