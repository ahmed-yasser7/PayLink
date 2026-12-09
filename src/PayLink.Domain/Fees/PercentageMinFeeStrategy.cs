namespace PayLink.Domain.Fees;

public class PercentageMinFeeStrategy : IFeeCalculationStrategy
{
    private readonly FeeOptions _options;

    public PercentageMinFeeStrategy(FeeOptions options)
    {
        _options = options;
    }

    public decimal CalculateFee(PricingContext context)
    {
        var fee = Math.Round(context.BillAmount * _options.TopUpRate, 2, MidpointRounding.AwayFromZero);

        return Math.Max(fee, _options.TopUpMinimum);
    }
}