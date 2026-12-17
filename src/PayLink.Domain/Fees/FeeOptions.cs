namespace PayLink.Domain.Fees;

public class FeeOptions
{
    public decimal FlatFee { get; set; } = 2.50m;
    public decimal TopUpRate { get; set; } = 0.015m;
    public decimal TopUpMinimum { get; set; } = 1m;
    public decimal InternetThreshold { get; set; } = 200m;
    public decimal InternetLowFee { get; set; } = 2m;
    public decimal InternetHighFee { get; set; } = 4m;
    public decimal AgentCommissionRate { get; set; } = 0.40m;
}