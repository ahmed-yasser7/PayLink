using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using PayLink.Application.Billers;
using PayLink.Domain.Common;
using PayLink.Infrastructure.Billers;

namespace PayLink.UnitTests.Billers;

public class NewBillerTests
{
    private sealed class FakeNewCoAdapter : IBillerAdapter
    {
        public Task<InquiryResult> InquireAsync(InquiryRequest r, CancellationToken ct = default) =>
            Task.FromResult(new InquiryResult(InquiryStatus.Unavailable, default!, null));
        public Task<BillerPaymentResult> PayAsync(BillerPaymentRequest r, CancellationToken ct = default) =>
            Task.FromResult(new BillerPaymentResult(BillerPaymentStatus.Paid, "NC-1", null, null));
        public Task<BillerStatusResult> QueryStatusAsync(string reference, CancellationToken ct = default) =>
            Task.FromResult(new BillerStatusResult(BillerStatusKind.Paid, null, null));
    }

    private static IConfiguration Config() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["PayLink:Billers:LiveBillerTimeoutSeconds"] = "10",
        ["PayLink:Billers:ElectroCo:BaseUrl"] = "http://x",
        ["PayLink:Billers:AquaCo:BaseUrl"] = "http://x",
        ["PayLink:Billers:TopUpNet:BaseUrl"] = "http://x",
        ["PayLink:Billers:TopUpNet:CallbackUrl"] = "http://x/cb",
    }).Build();

    [Fact]
    public void New_biller_is_added_with_one_adapter_and_one_registration_only()
    {
        var services = new ServiceCollection();
        services.AddBillerAdapters(Config());
        services.AddBillerAdapter("NewCo", _ => new FakeNewCoAdapter()); // the ONLY change for the new biller

        var factory = services.BuildServiceProvider().GetRequiredService<IBillerAdapterFactory>();

        Assert.IsType<FakeNewCoAdapter>(factory.GetAdapter("newco"));
        Assert.NotNull(factory.GetAdapter("electroco"));   // existing billers untouched
        Assert.NotNull(factory.GetAdapter("aquaco"));
        Assert.NotNull(factory.GetAdapter("topupnet"));
        Assert.Null(factory.GetAdapter("unknown"));
    }

    [Fact]
    public void Domain_and_Application_do_not_depend_on_Infrastructure()
    {
        foreach (var asm in new[] { typeof(IBillerAdapter).Assembly, typeof(Money).Assembly })
            Assert.DoesNotContain(asm.GetReferencedAssemblies(), a => a.Name == "PayLink.Infrastructure");
    }
}