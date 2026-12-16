using PayLink.Application.Fraud;

using Xunit;

namespace PayLink.Application.Tests;

public class AccountNotBlockedRuleTests
{
    private readonly FakeAccountBlocks _blocks = new();
    private readonly AccountNotBlockedRule _rule;

    public AccountNotBlockedRuleTests()
    {
        _rule = new AccountNotBlockedRule(_blocks);
    }

    [Fact]
    public async Task AccountNotBlocked_Passes()
    {
        FraudCheckResult result = await _rule.CheckAsync(FraudTestData.Context());

        Assert.True(result.Passed);
        Assert.Null(result.Reason);
    }

    [Fact]
    public async Task BlockedAccount_IsRejected_WithAccountBlockedReason()
    {
        _blocks.Blocked.Add(1);

        FraudCheckResult result = await _rule.CheckAsync(FraudTestData.Context(customerUserId: 1));

        Assert.False(result.Passed);
        Assert.Equal(RejectionReason.AccountBlocked, result.Reason);
        Assert.False(string.IsNullOrWhiteSpace(result.Detail));
    }

    [Fact]
    public async Task AnotherUsersBlock_DoesNotAffectThisCustomer()
    {
        _blocks.Blocked.Add(2);

        FraudCheckResult result = await _rule.CheckAsync(FraudTestData.Context(customerUserId: 1));

        Assert.True(result.Passed);
    }
}