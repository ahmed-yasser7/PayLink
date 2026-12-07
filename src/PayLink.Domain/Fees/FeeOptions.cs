namespace PayLink.Domain.Fees;

public class FeeOptions
{
    public decimal FlatFee { get; set; } = 2.50m;
    public decimal TopUpRate { get; set; } = 0.015m;
    public decimal TopUpMinimum { get; set; } = 1m;
}