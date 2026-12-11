namespace PayLink.Domain.Fees;

public class FlatFeeStrategy : IFeeCalculationStrategy
{
    private readonly FeeOptions _options;

    public FlatFeeStrategy(FeeOptions options)
    {
        _options = options;
    }

    public decimal CalculateFee(PricingContext context)
    {
        return _options.FlatFee;
    }
}