using PayLink.Application.Configuration;

using Xunit;

namespace PayLink.Application.Tests;

public class PayLinkOptionsValidatorTests
{
    private static readonly PayLinkOptionsValidator Validator = new();

    // The values from the brief (section 2.6). Same numbers as appsettings.json.
    private static PayLinkOptions Valid() => new()
    {
        Limits = new() { DailyLimitBasicEgp = 5000, DailyLimitVerifiedEgp = 30000, MinPaymentEgp = 5, MaxPaymentEgp = 10000 },
        Fees = new()
        {
            ElectricityFixedEgp = 2.50m,
            WaterFixedEgp = 2.50m,
            MobileTopUpRate = 0.015m,
            MobileTopUpMinimumEgp = 1,
            InternetTiers = new() { new() { UpToEgp = 200, FeeEgp = 2 }, new() { UpToEgp = null, FeeEgp = 4 } }
        },
        Commission = new() { AgentRate = 0.40m },
        Velocity = new() { MaxPayments = 5, WindowSeconds = 60, BlockMinutes = 10 },
        Billers = new() { LiveBillerTimeoutSeconds = 10 },
        Retry = new() { UnknownRetryDelaysMinutes = new() { 1, 5, 15 } },
        Notifications = new() { MaxRetries = 3 }
    };

    [Fact]
    public void BriefValues_AreValid() =>
        Assert.True(Validator.Validate(null, Valid()).Succeeded);

    [Fact]
    public void EmptyOptions_AreRejected_BecauseNothingHasADefault() =>
        Assert.True(Validator.Validate(null, new PayLinkOptions()).Failed);

    [Theory]
    [InlineData(40)]    // someone typed 40 instead of 0.40
    [InlineData(-0.1)]
    public void AgentRate_MustBeAFraction(double rate)
    {
        var o = Valid(); o.Commission.AgentRate = (decimal)rate;
        Assert.True(Validator.Validate(null, o).Failed);
    }

    [Fact]
    public void MobileRate_OfOnePointFive_IsRejected()
    {
        var o = Valid(); o.Fees.MobileTopUpRate = 1.5m;   // 150%, should be 0.015
        Assert.True(Validator.Validate(null, o).Failed);
    }

    [Fact]
    public void MinAboveMax_IsRejected()
    {
        var o = Valid(); o.Limits.MinPaymentEgp = 20000;
        Assert.True(Validator.Validate(null, o).Failed);
    }

    [Fact]
    public void VerifiedLimitBelowBasic_IsRejected()
    {
        var o = Valid(); o.Limits.DailyLimitVerifiedEgp = 1000;
        Assert.True(Validator.Validate(null, o).Failed);
    }

    [Fact]
    public void InternetTiers_WithoutOpenLastTier_AreRejected()
    {
        var o = Valid(); o.Fees.InternetTiers = new() { new() { UpToEgp = 200, FeeEgp = 2 } };
        Assert.True(Validator.Validate(null, o).Failed);
    }

    [Fact]
    public void InternetTiers_NotAscending_AreRejected()
    {
        var o = Valid();
        o.Fees.InternetTiers = new() { new() { UpToEgp = 200, FeeEgp = 2 }, new() { UpToEgp = 100, FeeEgp = 3 }, new() { UpToEgp = null, FeeEgp = 4 } };
        Assert.True(Validator.Validate(null, o).Failed);
    }

    [Fact]
    public void Promotion_WithBillerButNoDates_IsRejected()
    {
        var o = Valid(); o.Promotion = new() { BillerCode = "ELECTROCO" };
        Assert.True(Validator.Validate(null, o).Failed);
    }

    [Fact]
    public void Promotion_StartAfterEnd_IsRejected()
    {
        var o = Valid();
        o.Promotion = new() { BillerCode = "ELECTROCO", StartDate = new DateOnly(2026, 12, 20), EndDate = new DateOnly(2026, 12, 1) };
        Assert.True(Validator.Validate(null, o).Failed);
    }

    [Fact]
    public void Promotion_Disabled_NeedsNoDates() =>
        Assert.True(Validator.Validate(null, Valid()).Succeeded);

    [Fact]
    public void RetryDelays_Empty_AreRejected()
    {
        var o = Valid(); o.Retry.UnknownRetryDelaysMinutes = new();
        Assert.True(Validator.Validate(null, o).Failed);
    }
}