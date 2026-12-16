using PayLink.Application.Fraud;

using Xunit;

namespace PayLink.Application.Tests;

public class ServiceActiveRuleTests
{
    private readonly FakeServiceStatus _services = new();
    private readonly ServiceActiveRule _rule;

    public ServiceActiveRuleTests()
    {
        _rule = new ServiceActiveRule(_services);
    }

    [Fact]
    public async Task ActiveService_Passes()
    {
        FraudCheckResult result = await _rule.CheckAsync(FraudTestData.Context(serviceId: 10));

        Assert.True(result.Passed);
    }

    [Fact]
    public async Task InactiveService_IsRejected_WithServiceInactiveReason()
    {
        _services.Inactive.Add(10);

        FraudCheckResult result = await _rule.CheckAsync(FraudTestData.Context(serviceId: 10));

        Assert.False(result.Passed);
        Assert.Equal(RejectionReason.ServiceInactive, result.Reason);
        Assert.False(string.IsNullOrWhiteSpace(result.Detail));
    }
}