using PayLink.Domain.Common;
using Xunit;

namespace PayLink.Domain.Tests;

// TDD step 1 (red): commit this file BEFORE Money.cs exists, so the history shows the failing test first.
public class MoneyTests
{
    [Fact]
    public void Egp_RoundsToTwoDecimals_AwayFromZero()
    {
        Assert.Equal(2.51m, Money.Egp(2.505m).Amount);
        Assert.Equal(-2.51m, Money.Egp(-2.505m).Amount);
    }

    [Fact]
    public void Addition_IsExact_NoFloatingPointError()
    {
        var sum = Money.Egp(0.10m) + Money.Egp(0.20m);
        Assert.Equal(Money.Egp(0.30m), sum);
    }

    [Fact]
    public void Subtraction_CanGoNegative_AndReportsIt()
    {
        var diff = Money.Egp(10m) - Money.Egp(12.50m);
        Assert.True(diff.IsNegative);
        Assert.Equal(-2.50m, diff.Amount);
    }

    [Fact]
    public void Zero_IsNotNegative()
    {
        Assert.False(Money.Zero.IsNegative);
        Assert.True(Money.Zero.IsZero);
    }

    [Theory]
    [InlineData(35000, 350.00)]
    [InlineData(35250, 352.50)]
    [InlineData(1, 0.01)]
    public void Piasters_ConvertBothWays(long piasters, decimal egp)
    {
        Assert.Equal(Money.Egp(egp), Money.FromPiasters(piasters));
        Assert.Equal(piasters, Money.Egp(egp).ToPiasters());
    }

    [Theory]
    [InlineData(100, 0.015, 1.50)]   // 1.5% of 100
    [InlineData(50, 0.015, 0.75)]    // 1.5% of 50
    [InlineData(2.50, 0.40, 1.00)]   // agent commission: 40% of a 2.50 fee
    [InlineData(33.33, 0.015, 0.50)] // 0.49995 rounds to 0.50
    public void Percent_RoundsToTwoDecimals(decimal amount, decimal rate, decimal expected)
    {
        Assert.Equal(Money.Egp(expected), Money.Egp(amount).Percent(rate));
    }

    [Fact]
    public void Comparison_Works()
    {
        Assert.True(Money.Egp(5m) < Money.Egp(10m));
        Assert.True(Money.Egp(10000m) >= Money.Egp(10000m));
        Assert.Equal(Money.Egp(5m), Money.Min(Money.Egp(5m), Money.Egp(10m)));
        Assert.Equal(Money.Egp(10m), Money.Max(Money.Egp(5m), Money.Egp(10m)));
    }

    [Fact]
    public void ToString_UsesInvariantCulture_WithCurrency()
    {
        Assert.Equal("352.50 EGP", Money.Egp(352.5m).ToString());
    }
}
