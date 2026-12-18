using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using PayLink.Application.Configuration;
using PayLink.Application.Events;
using PayLink.Application.Fraud;
using PayLink.Infrastructure.Fraud;
using PayLink.Infrastructure.Notifications;

using Xunit;

namespace PayLink.Application.Tests;

public class FraudRegistrationTests
{
    private static ServiceProvider BuildProvider(Action<IServiceCollection> registerAfterFraudChain)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IOptionsMonitor<PayLinkOptions>>(FraudTestData.Monitor(FraudTestData.BriefOptions()));
        services.AddFraudChain();
        registerAfterFraudChain(services);
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task WithStandIns_ANormalPaymentPasses()
    {
        using ServiceProvider provider = BuildProvider(_ => { });
        using IServiceScope scope = provider.CreateScope();
        IFraudRule chain = scope.ServiceProvider.GetRequiredService<IFraudRule>();

        FraudCheckResult result = await chain.CheckAsync(FraudTestData.Context());

        Assert.True(result.Passed);
    }

    [Fact]
    public async Task APortRegisteredAfterAddFraudChain_ReplacesTheStandIn()
    {
        var blocks = new FakeAccountBlocks();
        blocks.Blocked.Add(1);
        using ServiceProvider provider = BuildProvider(services => services.AddSingleton<IAccountBlockPort>(blocks));
        using IServiceScope scope = provider.CreateScope();
        IFraudRule chain = scope.ServiceProvider.GetRequiredService<IFraudRule>();

        FraudCheckResult result = await chain.CheckAsync(FraudTestData.Context(customerUserId: 1));

        Assert.Equal(RejectionReason.AccountBlocked, result.Reason);
    }

    [Fact]
    public void WiredLikeProgram_ThePaymentNotificationHandlerIsRegisteredOnce()
    {
        // Program.cs calls AddNotifications() and AddFraudChain(). If AddFraudChain also registered
        // notifications, every payment event would reach the handler twice: two SMS and two push messages.
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IOptionsMonitor<PayLinkOptions>>(FraudTestData.Monitor(FraudTestData.BriefOptions()));
        services.AddNotifications();
        services.AddFraudChain();
        using ServiceProvider provider = services.BuildServiceProvider();

        Assert.Single(provider.GetServices<IEventHandler<PaymentStateChanged>>());
    }
}