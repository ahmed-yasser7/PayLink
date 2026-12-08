using PayLink.Domain.Billers;

namespace PayLink.Domain.Fees;

public class PricingStrategyFactory
{
    private readonly FeeOptions _options;

    public PricingStrategyFactory(FeeOptions options)
    {
        _options = options;
    }

    public IFeeCalculationStrategy ResolveStrategy(BillService service, Promotion? promotion, DateTimeOffset at)
    {
        if (promotion is not null && promotion.BillerId == service.BillerId && promotion.IsActiveAt(at))
            return new PromotionalZeroFeeStrategy();

        return service.ServiceType switch
        {
            ServiceType.Electricity or ServiceType.Water => new FlatFeeStrategy(_options),
            ServiceType.MobileTopUp => new PercentageMinFeeStrategy(_options),
            ServiceType.Internet => new TieredInternetFeeStrategy(_options),
            _ => throw new ArgumentOutOfRangeException(nameof(service), "Unknown service type")
        };
    }
}