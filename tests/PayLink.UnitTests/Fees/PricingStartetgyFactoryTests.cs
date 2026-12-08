using PayLink.Domain.Billers;
using PayLink.Domain.Fees;

namespace PayLink.UnitTests.Fees;

public class PricingStrategyFactoryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private readonly PricingStrategyFactory _factory = new(new FeeOptions());

    private static BillService ServiceOf(ServiceType type, Guid billerId) => new()
    {
        BillerId = billerId,
        ServiceType = type
    };

    private static Promotion PromotionFor(Guid billerId, DateTimeOffset start, DateTimeOffset end) => new()
    {
        BillerId = billerId,
        StartsAt = start,
        EndsAt = end
    };

    [Theory]
    [InlineData(ServiceType.Electricity, typeof(FlatFeeStrategy))]
    [InlineData(ServiceType.Water, typeof(FlatFeeStrategy))]
    [InlineData(ServiceType.MobileTopUp, typeof(PercentageMinFeeStrategy))]
    [InlineData(ServiceType.Internet, typeof(TieredInternetFeeStrategy))]
    public void ResolveStrategy_WithoutPromotion_ChoosesByServiceType(ServiceType type, Type expected)
    {
        var strategy = _factory.ResolveStrategy(ServiceOf(type, Guid.NewGuid()), null, Now);

        Assert.IsType(expected, strategy);
    }

    [Fact]
    public void ResolveStrategy_WithActivePromotionForTheSameBiller_ChoosesZeroFee()
    {
        var billerId = Guid.NewGuid();
        var promotion = PromotionFor(billerId, Now.AddDays(-1), Now.AddDays(1));

        var strategy = _factory.ResolveStrategy(ServiceOf(ServiceType.Electricity, billerId), promotion, Now);

        Assert.IsType<PromotionalZeroFeeStrategy>(strategy);
    }

    [Fact]
    public void ResolveStrategy_WithPromotionForAnotherBiller_IgnoresIt()
    {
        var promotion = PromotionFor(Guid.NewGuid(), Now.AddDays(-1), Now.AddDays(1));

        var strategy = _factory.ResolveStrategy(ServiceOf(ServiceType.Electricity, Guid.NewGuid()), promotion, Now);

        Assert.IsType<FlatFeeStrategy>(strategy);
    }

    [Fact]
    public void ResolveStrategy_WithExpiredPromotion_IgnoresIt()
    {
        var billerId = Guid.NewGuid();
        var promotion = PromotionFor(billerId, Now.AddDays(-10), Now.AddDays(-1));

        var strategy = _factory.ResolveStrategy(ServiceOf(ServiceType.Electricity, billerId), promotion, Now);

        Assert.IsType<FlatFeeStrategy>(strategy);
    }
}