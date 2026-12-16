using System.Globalization;

using PayLink.Application.Configuration;
using PayLink.Application.Fraud;
using PayLink.Domain.Common;
using PayLink.Domain.Wallets;

using Xunit;

namespace PayLink.Application.Tests;

public class DailyLimitRuleTests
{
    private readonly FakeVerificationLevels _levels = new();
    private readonly FakePaymentHistory _history = new();
    private readonly PayLinkOptions _options = FraudTestData.BriefOptions();
    private readonly DailyLimitRule _rule;

    public DailyLimitRuleTests()
    {
        _rule = new DailyLimitRule(_levels, _history, FraudTestData.Monitor(_options));
    }

    // The default payment in these tests has TOTAL 352.50 (bill 350 + fee 2.50).
    [Theory]
    [InlineData(VerificationLevel.Basic, 4647.50, true)]      // exactly 5,000.00: allowed
    [InlineData(VerificationLevel.Basic, 4647.51, false)]     // 5,000.01: rejected
    [InlineData(VerificationLevel.Basic, 10000, false)]
    [InlineData(VerificationLevel.Verified, 29647.50, true)]  // exactly 30,000.00
    [InlineData(VerificationLevel.Verified, 29647.51, false)]
    [InlineData(VerificationLevel.Verified, 10000, true)]     // would be rejected for a basic account
    public async Task LimitDependsOnVerificationLevel_AndIsInclusive(VerificationLevel level, decimal committed, bool expectedPass)
    {
        _levels.Set(1, level);
        _history.CommittedToday = Money.Egp(committed);

        FraudCheckResult result = await _rule.CheckAsync(FraudTestData.Context());

        Assert.Equal(expectedPass, result.Passed);
        if (!expectedPass)
        {
            Assert.Equal(RejectionReason.DailyLimitExceeded, result.Reason);
            Assert.False(string.IsNullOrWhiteSpace(result.Detail));
        }
    }

    [Fact]
    public async Task LimitIsCheckedOnTheTotal_NotOnTheBillAmount()
    {
        // bill 4,998 alone is under 5,000, but bill + fee = 5,000.50
        FraudCheckResult result = await _rule.CheckAsync(FraudTestData.Context(bill: 4998m, fee: 2.50m));

        Assert.False(result.Passed);
        Assert.Equal(RejectionReason.DailyLimitExceeded, result.Reason);
    }

    // December: Cairo is UTC+2, so the Cairo day starts at 22:00 UTC the evening before.
    // Summer (UTC+3) is not tested here because it depends on the time zone database of the machine.
    [Theory]
    [InlineData("2026-12-16T10:00:00Z", "2026-12-15T22:00:00Z")]   // mid-day
    [InlineData("2026-12-15T22:30:00Z", "2026-12-15T22:00:00Z")]   // 00:30 Cairo: already the new day
    [InlineData("2026-12-15T21:59:00Z", "2026-12-14T22:00:00Z")]   // 23:59 Cairo: still the previous day
    public async Task TodaysTotal_IsReadSinceCairoMidnight(string at, string expectedSince)
    {
        DateTimeOffset checkedAt = DateTimeOffset.Parse(at, CultureInfo.InvariantCulture);

        await _rule.CheckAsync(FraudTestData.Context(at: checkedAt));

        Assert.Equal(DateTimeOffset.Parse(expectedSince, CultureInfo.InvariantCulture), _history.LastSumSince);
    }

    [Fact]
    public async Task LimitComesFromConfiguration()
    {
        _options.Limits.DailyLimitBasicEgp = 1000;
        _history.CommittedToday = Money.Egp(700m);   // 700 + 352.50 = 1,052.50 > 1,000

        FraudCheckResult result = await _rule.CheckAsync(FraudTestData.Context());

        Assert.False(result.Passed);
        Assert.Equal(RejectionReason.DailyLimitExceeded, result.Reason);
    }
}