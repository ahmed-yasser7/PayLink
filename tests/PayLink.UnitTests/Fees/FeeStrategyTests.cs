using PayLink.Domain.Fees;

namespace PayLink.UnitTests.Fees;

public class FeeStrategyTests
{
    [Fact]
    public void FlatFee_IsTwoAndAHalfEgp()
    {
        var strategy = new FlatFeeStrategy(new FeeOptions());
        var context = new PricingContext(350m, ServiceType.Electricity);

        var fee = strategy.CalculateFee(context);

        Assert.Equal(2.50m, fee);
    }
    [Fact]
    public void PercentageFee_IsOnePointFivePercentOfTheAmount()
    {
        var strategy = new PercentageMinFeeStrategy(new FeeOptions());

        var fee = strategy.CalculateFee(new PricingContext(100m, ServiceType.MobileTopUp));

        Assert.Equal(1.50m, fee);
    }

    [Fact]
    public void PercentageFee_NeverGoesBelowTheMinimum()
    {
        var strategy = new PercentageMinFeeStrategy(new FeeOptions());

        var fee = strategy.CalculateFee(new PricingContext(10m, ServiceType.MobileTopUp));

        Assert.Equal(1.00m, fee);
    }

    [Fact]
    public void PercentageFee_IsRoundedToTwoDecimals()
    {
        var strategy = new PercentageMinFeeStrategy(new FeeOptions());

        var fee = strategy.CalculateFee(new PricingContext(123.45m, ServiceType.MobileTopUp));

        Assert.Equal(1.85m, fee);
    }
    [Fact]
    public void TieredFee_IsTwoEgpUpToTwoHundred()
    {
        var strategy = new TieredInternetFeeStrategy(new FeeOptions());

        var fee = strategy.CalculateFee(new PricingContext(200m, ServiceType.Internet));

        Assert.Equal(2m, fee);
    }

    [Fact]
    public void TieredFee_IsFourEgpAboveTwoHundred()
    {
        var strategy = new TieredInternetFeeStrategy(new FeeOptions());

        var fee = strategy.CalculateFee(new PricingContext(200.01m, ServiceType.Internet));

        Assert.Equal(4m, fee);
    }
    [Fact]
    public void PromotionalFee_IsZero()
    {
        var strategy = new PromotionalZeroFeeStrategy();

        var fee = strategy.CalculateFee(new PricingContext(350m, ServiceType.Electricity));

        Assert.Equal(0m, fee);
    }
}