namespace PayLink.Domain.Fees;

public class TieredInternetFeeStrategy : IFeeCalculationStrategy
{
    private readonly FeeOptions _options;

    public TieredInternetFeeStrategy(FeeOptions options)
    {
        _options = options;
    }

    public decimal CalculateFee(PricingContext context)
    {
        if (context.BillAmount <= _options.InternetThreshold)
            return _options.InternetLowFee;

        return _options.InternetHighFee;
    }
}