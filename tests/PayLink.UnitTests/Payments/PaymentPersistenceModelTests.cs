using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using PayLink.Application.Payments;
using PayLink.Domain.Common;
using PayLink.Domain.Payments;
using PayLink.Infrastructure;
using PayLink.Infrastructure.Persistence;

namespace PayLink.UnitTests.Payments;

public class PaymentPersistenceModelTests
{
    private static PayLinkDbContext CreateModelOnlyContext()
    {
        var options = new DbContextOptionsBuilder<PayLinkDbContext>()
            .UseSqlServer("Server=localhost,1433;Database=PayLinkModelTest;TrustServerCertificate=True")
            .Options;
        return new PayLinkDbContext(options);
    }

    [Fact]
    public void Payment_Create_SetsIdsBillerCodeAndIdempotencyKey()
    {
        var at = new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero);

        var payment = Payment.Create(
            "PL-1001",
            42L,
            "ELECTROCO",
            "idem-1001",
            Money.Egp(123.45m),
            Money.Egp(2.50m),
            at);

        Assert.NotEqual(Guid.Empty, payment.Id);
        Assert.Equal("PL-1001", payment.Reference);
        Assert.Equal(42L, payment.CustomerUserId);
        Assert.Equal("ELECTROCO", payment.BillerCode);
        Assert.Equal("idem-1001", payment.IdempotencyKey);
        Assert.Equal(Money.Egp(123.45m), payment.BillAmount);
        Assert.Equal(Money.Egp(2.50m), payment.Fee);
        Assert.Equal(Money.Egp(125.95m), payment.Total);
        Assert.Equal(PaymentStatus.Initiated, payment.Status);
    }

    [Fact]
    public void EfModel_MapsPayment_WithSnakeCaseNamesDecimalMoneyStatusStringAndRowVersion()
    {
        using var db = CreateModelOnlyContext();
        var entity = db.Model.FindEntityType(typeof(Payment));

        Assert.NotNull(entity);
        Assert.Equal("payment", entity.GetTableName());

        var pk = entity.FindPrimaryKey();
        Assert.NotNull(pk);
        var idProp = Assert.Single(pk.Properties);
        Assert.Equal("payment_id", idProp.GetColumnName());
        Assert.Equal(typeof(Guid), idProp.ClrType);

        Assert.Equal("customer_id", entity.FindProperty(nameof(Payment.CustomerUserId))?.GetColumnName());
        Assert.Equal("biller_code", entity.FindProperty(nameof(Payment.BillerCode))?.GetColumnName());
        Assert.Equal("reference_no", entity.FindProperty(nameof(Payment.Reference))?.GetColumnName());
        Assert.Equal("idempotency_key", entity.FindProperty(nameof(Payment.IdempotencyKey))?.GetColumnName());

        var billAmount = entity.FindProperty(nameof(Payment.BillAmount));
        var fee = entity.FindProperty(nameof(Payment.Fee));
        Assert.Equal("amount", billAmount?.GetColumnName());
        Assert.Equal("decimal(18,2)", billAmount?.GetColumnType());
        Assert.Equal("fee_amount", fee?.GetColumnName());
        Assert.Equal("decimal(18,2)", fee?.GetColumnType());

        Assert.Null(entity.FindProperty(nameof(Payment.Total)));
        Assert.Null(entity.FindProperty(nameof(Payment.Status)));

        var persistedStatus = entity.FindProperty("PersistedStatus");
        Assert.NotNull(persistedStatus);
        Assert.Equal("status", persistedStatus.GetColumnName());
        Assert.Equal(32, persistedStatus.GetMaxLength());
        Assert.Equal(typeof(string), persistedStatus.FindTypeMapping()?.ClrType);

        var rowVersion = entity.FindProperty("RowVersion");
        Assert.NotNull(rowVersion);
        Assert.Equal("row_version", rowVersion.GetColumnName());
        Assert.Equal(typeof(byte[]), rowVersion.ClrType);
        Assert.True(rowVersion.IsConcurrencyToken);
        Assert.Equal(ValueGenerated.OnAddOrUpdate, rowVersion.ValueGenerated);
    }

    [Fact]
    public void EfModel_HasUniqueIndexes_OnReference_AndCustomerIdempotencyKey()
    {
        using var db = CreateModelOnlyContext();
        var entity = db.Model.FindEntityType(typeof(Payment));
        Assert.NotNull(entity);

        var refIndex = entity.GetIndexes()
            .FirstOrDefault(i => i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(new[] { nameof(Payment.Reference) }));
        Assert.NotNull(refIndex);

        var idemIndex = entity.GetIndexes()
            .FirstOrDefault(i => i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(new[] { nameof(Payment.CustomerUserId), nameof(Payment.IdempotencyKey) }));
        Assert.NotNull(idemIndex);
    }

    [Fact]
    public void EfModel_MapsPaymentStatusHistory_WithShadowPkFkAndUniqueSequence()
    {
        using var db = CreateModelOnlyContext();
        var entity = db.Model.FindEntityType(typeof(PaymentStatusHistory));

        Assert.NotNull(entity);
        Assert.Equal("payment_status_history", entity.GetTableName());

        var pk = entity.FindPrimaryKey();
        Assert.NotNull(pk);
        var idProp = Assert.Single(pk.Properties);
        Assert.Equal("history_id", idProp.GetColumnName());
        Assert.Equal(typeof(Guid), idProp.ClrType);
        Assert.True(idProp.IsShadowProperty());

        var fkProp = entity.FindProperty("PaymentId");
        Assert.NotNull(fkProp);
        Assert.Equal("payment_id", fkProp.GetColumnName());
        Assert.Equal(typeof(Guid), fkProp.ClrType);
        Assert.True(fkProp.IsShadowProperty());

        var seqProp = entity.FindProperty("Sequence");
        Assert.NotNull(seqProp);
        Assert.Equal("sequence", seqProp.GetColumnName());
        Assert.Equal(typeof(int), seqProp.ClrType);
        Assert.True(seqProp.IsShadowProperty());

        var seqIndex = entity.GetIndexes()
            .FirstOrDefault(i => i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(new[] { "PaymentId", "Sequence" }));
        Assert.NotNull(seqIndex);

        Assert.Equal("from_status", entity.FindProperty(nameof(PaymentStatusHistory.From))?.GetColumnName());
        Assert.Equal("to_status", entity.FindProperty(nameof(PaymentStatusHistory.To))?.GetColumnName());
        Assert.Equal("reason", entity.FindProperty(nameof(PaymentStatusHistory.Reason))?.GetColumnName());
        Assert.Equal("changed_at", entity.FindProperty(nameof(PaymentStatusHistory.OccurredAt))?.GetColumnName());
    }

    [Fact]
    public void AddPersistence_RegistersPaymentRepositoryAndResolver()
    {
        var services = new ServiceCollection();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = "Server=localhost,1433;Database=PayLinkTest;TrustServerCertificate=True"
            })
            .Build();

        services.AddLogging();
        services.AddPersistence(config);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IPaymentRepository>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IPaymentResolver>());
    }
}
