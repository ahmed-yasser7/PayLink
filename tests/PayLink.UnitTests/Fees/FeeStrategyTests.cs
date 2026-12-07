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
}