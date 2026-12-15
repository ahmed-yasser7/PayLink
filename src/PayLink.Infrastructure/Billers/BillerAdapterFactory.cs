using PayLink.Application.Billers;

namespace PayLink.Infrastructure.Billers;

/// <summary>Factory pattern: looks up the adapter by biller code. Adding a biller = registering one more adapter.</summary>
public sealed class BillerAdapterFactory : IBillerAdapterFactory
{
    private readonly Dictionary<string, IBillerAdapter> _adapters;

    public BillerAdapterFactory(IReadOnlyDictionary<string, IBillerAdapter> adapters) =>
        _adapters = new Dictionary<string, IBillerAdapter>(adapters, StringComparer.OrdinalIgnoreCase);

    public IBillerAdapter? GetAdapter(string billerCode) =>
        _adapters.GetValueOrDefault(billerCode);
}