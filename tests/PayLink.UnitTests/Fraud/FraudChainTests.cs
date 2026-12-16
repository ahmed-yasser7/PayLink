using PayLink.Application.Configuration;
using PayLink.Application.Fraud;
using PayLink.Domain.Common;
using PayLink.Domain.Wallets;

using Xunit;

namespace PayLink.Application.Tests;

public class FraudChainTests
{
    private readonly FakeAccountBlocks _blocks = new();
    private readonly FakeVerificationLevels _levels = new();
    private readonly FakeServiceStatus _services = new();
    private readonly FakePaymentHistory _history = new();
    private readonly IFraudRule _chain;

    public FraudChainTests()
    {
        PayLinkOptions options = FraudTestData.BriefOptions();
        _chain = FraudChainFactory.Create(_blocks, _levels, _services, _history, FraudTestData.Monitor(options));
    }

    [Fact]
    public async Task NormalPayment_PassesAllFiveRules()
    {
        FraudCheckResult result = await _chain.CheckAsync(FraudTestData.Context());

        Assert.True(result.Passed);
    }

    [Fact]
    public async Task BlockedAccount_IsReportedBefore_InactiveService()
    {
        _blocks.Blocked.Add(1);
        _services.Inactive.Add(10);

        FraudCheckResult result = await _chain.CheckAsync(FraudTestData.Context());

        Assert.Equal(RejectionReason.AccountBlocked, result.Reason);
    }

    [Fact]
    public async Task InactiveService_IsReportedBefore_DailyLimit()
    {
        _services.Inactive.Add(10);
        _history.CommittedToday = Money.Egp(5000m);

        FraudCheckResult result = await _chain.CheckAsync(FraudTestData.Context());

        Assert.Equal(RejectionReason.ServiceInactive, result.Reason);
    }

    [Fact]
    public async Task DailyLimit_IsReportedBefore_Velocity_AndDoesNotBlockTheAccount()
    {
        _history.CommittedToday = Money.Egp(5000m);
        _history.RecentAttempts = 5;

        FraudCheckResult result = await _chain.CheckAsync(FraudTestData.Context());

        Assert.Equal(RejectionReason.DailyLimitExceeded, result.Reason);
        Assert.Empty(_blocks.BlockCalls);
    }

    [Fact]
    public async Task Velocity_IsReportedBefore_AmountRange()
    {
        _levels.Set(1, VerificationLevel.Verified);   // so the 20,000 total is not stopped by the daily limit
        _history.RecentAttempts = 5;

        FraudCheckResult result = await _chain.CheckAsync(FraudTestData.Context(bill: 20000m));

        Assert.Equal(RejectionReason.VelocityExceeded, result.Reason);
    }

    [Fact]
    public async Task AmountRange_IsTheLastRule()
    {
        _levels.Set(1, VerificationLevel.Verified);

        FraudCheckResult result = await _chain.CheckAsync(FraudTestData.Context(bill: 20000m));

        Assert.Equal(RejectionReason.AboveMaximumAmount, result.Reason);
    }

    [Fact]
    public async Task AfterVelocityTrips_TheNextPaymentIsStoppedByTheBlock()
    {
        _history.RecentAttempts = 5;
        await _chain.CheckAsync(FraudTestData.Context());   // 6th payment: rejected and blocks the account
        _history.RecentAttempts = 0;

        FraudCheckResult next = await _chain.CheckAsync(FraudTestData.Context());

        Assert.Equal(RejectionReason.AccountBlocked, next.Reason);
    }

    [Fact]
    public async Task ChainStopsAtTheFirstFailure_LaterRulesAreNotConsulted()
    {
        _blocks.Blocked.Add(1);

        await _chain.CheckAsync(FraudTestData.Context());

        Assert.Equal(0, _history.SumCalls);
        Assert.Equal(0, _history.CountCalls);
    }

    [Fact]
    public void SetNext_ReturnsTheNextRule_SoChainsCanBeBuiltFluently()
    {
        var first = new AccountNotBlockedRule(_blocks);
        var second = new ServiceActiveRule(_services);

        Assert.Same(second, first.SetNext(second));
    }
}