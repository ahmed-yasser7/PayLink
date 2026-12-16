using PayLink.Application.Configuration;
using PayLink.Application.Fraud;

using Xunit;

namespace PayLink.Application.Tests;

public class VelocityRuleTests
{
    private readonly FakePaymentHistory _history = new();
    private readonly FakeAccountBlocks _blocks = new();
    private readonly PayLinkOptions _options = FraudTestData.BriefOptions();
    private readonly VelocityRule _rule;

    public VelocityRuleTests()
    {
        _rule = new VelocityRule(_history, _blocks, FraudTestData.Monitor(_options));
    }

    [Fact]
    public async Task FifthPaymentInTheWindow_Passes_AndDoesNotBlock()
    {
        _history.RecentAttempts = 4;   // this one is the 5th

        FraudCheckResult result = await _rule.CheckAsync(FraudTestData.Context());

        Assert.True(result.Passed);
        Assert.Empty(_blocks.BlockCalls);
    }

    [Fact]
    public async Task SixthPaymentInTheWindow_IsRejected_AndTheAccountIsBlockedForTenMinutes()
    {
        _history.RecentAttempts = 5;   // this one is the 6th: "more than 5"

        FraudCheckResult result = await _rule.CheckAsync(FraudTestData.Context(customerUserId: 1));

        Assert.False(result.Passed);
        Assert.Equal(RejectionReason.VelocityExceeded, result.Reason);

        BlockCall call = Assert.Single(_blocks.BlockCalls);
        Assert.Equal(1, call.UserId);
        Assert.Equal(FraudTestData.T0.AddMinutes(10), call.Until);
        Assert.False(string.IsNullOrWhiteSpace(call.Reason));
        Assert.Equal(VelocityRule.SystemActorUserId, call.ActorUserId);
    }

    [Fact]
    public async Task Attempts_AreCountedFromTheStartOfTheWindow()
    {
        await _rule.CheckAsync(FraudTestData.Context());

        Assert.Equal(FraudTestData.T0.AddSeconds(-60), _history.LastCountSince);
    }

    [Fact]
    public async Task MaxWindowAndBlockDuration_ComeFromConfiguration()
    {
        _options.Velocity.MaxPayments = 2;
        _options.Velocity.WindowSeconds = 30;
        _options.Velocity.BlockMinutes = 20;
        _history.RecentAttempts = 2;   // this one is the 3rd

        FraudCheckResult result = await _rule.CheckAsync(FraudTestData.Context());

        Assert.False(result.Passed);
        Assert.Equal(FraudTestData.T0.AddSeconds(-30), _history.LastCountSince);
        Assert.Equal(FraudTestData.T0.AddMinutes(20), Assert.Single(_blocks.BlockCalls).Until);
    }
}