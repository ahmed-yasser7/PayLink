namespace PayLink.Application.Payments;

/// <summary>
/// Port: finds which biller serves a service, so PayBill can pick the biller adapter.
/// The Biller Catalog (C) owns the service and biller tables; until it offers this lookup,
/// a stand-in implementation is registered (known gap).
/// </summary>
public interface IServiceLookupPort
{
    /// <summary>The biller code (for example "electroco"), or null when the service does not exist.</summary>
    Task<string?> GetBillerCodeAsync(long serviceId, CancellationToken ct = default);
}