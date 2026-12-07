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
}