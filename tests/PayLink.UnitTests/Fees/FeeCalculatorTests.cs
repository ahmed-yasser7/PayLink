using PayLink.Application.Billers;
using PayLink.Application.Fees;
using PayLink.Domain.Billers;
using PayLink.Domain.Common;
using PayLink.Domain.Fees;

namespace PayLink.UnitTests.Fees;

public class FeeCalculatorTests
{
    private const long ElectricityServiceId = 10;
    private const long ElectroCoBillerId = 1;
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeCatalog _catalog = new();
    private readonly FeeCalculator _calculator;

    public FeeCalculatorTests()
    {
        var options = new FeeOptions();
        _calculator = new FeeCalculator(_catalog, new PricingStrategyFactory(options), options);

        _catalog.Services[ElectricityServiceId] = new BillService
        {
            ServiceId = ElectricityServiceId,
            BillerId = ElectroCoBillerId,
            ServiceType = ServiceType.Electricity
        };
    }

    [Fact]
    public async Task CalculateFee_ForElectricity_IsTheFlatFee()
    {
        var fee = await _calculator.CalculateFeeAsync(ElectricityServiceId, Money.Egp(350m), Now);

        Assert.Equal(Money.Egp(2.50m), fee);
    }

    [Fact]
    public async Task CalculateFee_DuringAPromotionForThatBiller_IsZero()
    {
        _catalog.Promotion = new Promotion
        {
            BillerId = ElectroCoBillerId,
            StartsAt = Now.AddDays(-1),
            EndsAt = Now.AddDays(1)
        };

        var fee = await _calculator.CalculateFeeAsync(ElectricityServiceId, Money.Egp(350m), Now);

        Assert.Equal(Money.Zero, fee);
    }

    [Fact]
    public async Task CalculateFee_ForAnUnknownService_Throws()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => _calculator.CalculateFeeAsync(404, Money.Egp(350m), Now));
    }

    [Fact]
    public void CalculateAgentCommission_IsFortyPercentOfTheFee()
    {
        Assert.Equal(Money.Egp(1.00m), _calculator.CalculateAgentCommission(Money.Egp(2.50m)));
    }

    [Fact]
    public void CalculateAgentCommission_OnAZeroFee_IsZero()
    {
        Assert.Equal(Money.Zero, _calculator.CalculateAgentCommission(Money.Zero));
    }

    // A catalog that keeps services in a dictionary and holds at most one promotion.
    private class FakeCatalog : IBillerCatalog
    {
        public Dictionary<long, BillService> Services { get; } = new();
        public Promotion? Promotion { get; set; }

        public Task<BillService?> GetServiceAsync(long serviceId, CancellationToken ct = default)
        {
            return Task.FromResult(Services.GetValueOrDefault(serviceId));
        }

        public Task<Promotion?> GetPromotionForBillerAsync(long billerId, CancellationToken ct = default)
        {
            var match = Promotion is not null && Promotion.BillerId == billerId ? Promotion : null;
            return Task.FromResult(match);
        }
    }
}