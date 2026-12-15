using PayLink.Application.Billers;
using PayLink.Infrastructure.Billers;

using Xunit;

namespace PayLink.UnitTests.Billers;

public class BillerAdapterFactoryTests
{
    private sealed class FakeAdapter : IBillerAdapter
    {
        public Task<InquiryResult> InquireAsync(InquiryRequest r, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<BillerPaymentResult> PayAsync(BillerPaymentRequest r, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<BillerStatusResult> QueryStatusAsync(string p, CancellationToken ct = default) => throw new NotImplementedException();
    }

    [Fact]
    public void GetAdapter_KnownCode_ReturnsThatAdapter()
    {
        var electro = new FakeAdapter();
        var factory = new BillerAdapterFactory(new Dictionary<string, IBillerAdapter> { ["electroco"] = electro });
        Assert.Same(electro, factory.GetAdapter("electroco"));
    }

    [Fact]
    public void GetAdapter_IsCaseInsensitive()
    {
        var electro = new FakeAdapter();
        var factory = new BillerAdapterFactory(new Dictionary<string, IBillerAdapter> { ["electroco"] = electro });
        Assert.Same(electro, factory.GetAdapter("ElectroCo"));
    }

    [Fact]
    public void GetAdapter_UnknownCode_ReturnsNull()
    {
        var factory = new BillerAdapterFactory(new Dictionary<string, IBillerAdapter>());
        Assert.Null(factory.GetAdapter("nope"));
    }

    [Fact]
    public void GetAdapter_EachCodeReturnsItsOwnAdapter()
    {
        var a = new FakeAdapter();
        var b = new FakeAdapter();
        var factory = new BillerAdapterFactory(new Dictionary<string, IBillerAdapter> { ["electroco"] = a, ["aquaco"] = b });
        Assert.Same(a, factory.GetAdapter("electroco"));
        Assert.Same(b, factory.GetAdapter("aquaco"));
    }
}