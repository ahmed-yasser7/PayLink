using PayLink.Application.Configuration;
using PayLink.Application.Fraud;

using Xunit;

namespace PayLink.Application.Tests;

public class AmountRangeRuleTests
{
    private readonly PayLinkOptions _options = FraudTestData.BriefOptions();
    private readonly AmountRangeRule _rule;

    public AmountRangeRuleTests()
    {
        _rule = new AmountRangeRule(FraudTestData.Monitor(_options));
    }

    [Theory]
    [InlineData(5)]         // minimum is allowed
    [InlineData(5.01)]
    [InlineData(9999.99)]
    [InlineData(10000)]     // maximum is allowed
    public async Task BillAmountInsideTheRange_Passes(decimal bill)
    {
        FraudCheckResult result = await _rule.CheckAsync(FraudTestData.Context(bill: bill));

        Assert.True(result.Passed);
    }

    [Theory]
    [InlineData(4.99, RejectionReason.BelowMinimumAmount)]
    [InlineData(0.01, RejectionReason.BelowMinimumAmount)]
    [InlineData(10000.01, RejectionReason.AboveMaximumAmount)]
    [InlineData(25000, RejectionReason.AboveMaximumAmount)]
    public async Task BillAmountOutsideTheRange_IsRejected_WithTheMatchingReason(decimal bill, RejectionReason expected)
    {
        FraudCheckResult result = await _rule.CheckAsync(FraudTestData.Context(bill: bill));

        Assert.False(result.Passed);
        Assert.Equal(expected, result.Reason);
        Assert.False(string.IsNullOrWhiteSpace(result.Detail));
    }

    [Fact]
    public async Task RangeIsCheckedOnTheBill_NotOnTheTotal()
    {
        // bill 9,999 is allowed even though bill + fee = 10,001.50
        FraudCheckResult result = await _rule.CheckAsync(FraudTestData.Context(bill: 9999m, fee: 2.50m));

        Assert.True(result.Passed);
    }

    [Fact]
    public async Task LimitsComeFromConfiguration()
    {
        _options.Limits.MaxPaymentEgp = 1000;

        FraudCheckResult result = await _rule.CheckAsync(FraudTestData.Context(bill: 1000.01m));

        Assert.False(result.Passed);
        Assert.Equal(RejectionReason.AboveMaximumAmount, result.Reason);
    }
}