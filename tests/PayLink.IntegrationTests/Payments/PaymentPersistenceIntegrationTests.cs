using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using PayLink.Application.Payments;
using PayLink.Domain.Common;
using PayLink.Domain.Payments;
using PayLink.Infrastructure;
using PayLink.Infrastructure.Persistence;

namespace PayLink.IntegrationTests.Payments;

public sealed class PaymentPersistenceFixture : IAsyncLifetime
{
    public string? ConnectionString { get; private set; }

    public async Task InitializeAsync()
    {
        var baseCs = Environment.GetEnvironmentVariable(SqlServerFactAttribute.EnvVarName);
        if (string.IsNullOrWhiteSpace(baseCs))
        {
            return;
        }

        var builder = new SqlConnectionStringBuilder(baseCs)
        {
            InitialCatalog = $"PayLink_Test_{Guid.NewGuid():N}"
        };
        ConnectionString = builder.ConnectionString;

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PayLinkDbContext>();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        if (string.IsNullOrWhiteSpace(ConnectionString))
        {
            return;
        }

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PayLinkDbContext>();
        await db.Database.EnsureDeletedAsync();
    }

    public AsyncServiceScope CreateScope()
    {
        var services = new ServiceCollection();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = ConnectionString
            })
            .Build();

        services.AddLogging();
        services.AddPersistence(config);

        var provider = services.BuildServiceProvider();
        return provider.CreateAsyncScope();
    }
}

public class PaymentPersistenceIntegrationTests(PaymentPersistenceFixture fixture)
    : IClassFixture<PaymentPersistenceFixture>
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    public static IEnumerable<object[]> AllStatuses() =>
        Enum.GetValues<PaymentStatus>().Select(s => new object[] { s });

    private static Payment CreateInStatus(string reference, long customerId, string idempotencyKey, PaymentStatus target)
    {
        var p = Payment.Create(reference, customerId, "ELECTROCO", idempotencyKey, Money.Egp(123.45m), Money.Egp(2.50m), T0);
        switch (target)
        {
            case PaymentStatus.Initiated:
                break;
            case PaymentStatus.FundsHeld:
                p.ApproveAndHoldFunds(T0.AddSeconds(1));
                break;
            case PaymentStatus.SentToBiller:
                p.ApproveAndHoldFunds(T0.AddSeconds(1));
                p.SendToBiller(T0.AddSeconds(2));
                break;
            case PaymentStatus.Unknown:
                p.ApproveAndHoldFunds(T0.AddSeconds(1));
                p.SendToBiller(T0.AddSeconds(2));
                p.MarkUnknown(T0.AddSeconds(3));
                break;
            case PaymentStatus.Completed:
                p.ApproveAndHoldFunds(T0.AddSeconds(1));
                p.SendToBiller(T0.AddSeconds(2));
                p.ApplyBillerSuccess(T0.AddSeconds(3));
                break;
            case PaymentStatus.Rejected:
                p.Reject("Daily limit exceeded", T0.AddSeconds(1));
                break;
            case PaymentStatus.Failed:
                p.ApproveAndHoldFunds(T0.AddSeconds(1));
                p.SendToBiller(T0.AddSeconds(2));
                p.ApplyBillerRefusal("Biller refused", T0.AddSeconds(3));
                break;
            case PaymentStatus.Refunded:
                p.ApproveAndHoldFunds(T0.AddSeconds(1));
                p.SendToBiller(T0.AddSeconds(2));
                p.ApplyBillerRefusal("Biller refused", T0.AddSeconds(3));
                p.MarkRefunded(T0.AddSeconds(4));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(target));
        }

        return p;
    }

    [SqlServerTheory]
    [MemberData(nameof(AllStatuses))]
    public async Task RoundTrip_EveryStatus_RestoresStateFieldsAndHistory(PaymentStatus status)
    {
        var reference = $"PL-RT-{status}-{Guid.NewGuid():N}"[..24];
        var idemKey = $"idem-{Guid.NewGuid():N}";
        var created = CreateInStatus(reference, 101L, idemKey, status);

        await using (var writeScope = fixture.CreateScope())
        {
            var repo = writeScope.ServiceProvider.GetRequiredService<IPaymentRepository>();
            await repo.AddAsync(created);
            await repo.SaveChangesAsync();
        }

        await using var readScope = fixture.CreateScope();
        var readRepo = readScope.ServiceProvider.GetRequiredService<IPaymentRepository>();
        var loaded = await readRepo.GetByReferenceAsync(reference);

        Assert.NotNull(loaded);
        Assert.Equal(created.Id, loaded.Id);
        Assert.Equal(created.CustomerUserId, loaded.CustomerUserId);
        Assert.Equal(created.BillerCode, loaded.BillerCode);
        Assert.Equal(created.Reference, loaded.Reference);
        Assert.Equal(created.IdempotencyKey, loaded.IdempotencyKey);
        Assert.Equal(status, loaded.Status);
        Assert.Equal(created.History.Count, loaded.History.Count);
        for (var i = 0; i < created.History.Count; i++)
        {
            Assert.Equal(created.History[i], loaded.History[i]);
        }
    }

    [SqlServerFact]
    public async Task RoundTrip_Money_TwoDecimals_PreservesExactValues()
    {
        var reference = $"PL-MNY-{Guid.NewGuid():N}"[..24];
        var payment = Payment.Create(
            reference,
            102L,
            "AQUACO",
            $"idem-{Guid.NewGuid():N}",
            Money.Egp(123.45m),
            Money.Egp(19.99m),
            T0);

        await using (var writeScope = fixture.CreateScope())
        {
            var repo = writeScope.ServiceProvider.GetRequiredService<IPaymentRepository>();
            await repo.AddAsync(payment);
            await repo.SaveChangesAsync();
        }

        await using var readScope = fixture.CreateScope();
        var readRepo = readScope.ServiceProvider.GetRequiredService<IPaymentRepository>();
        var loaded = await readRepo.GetByReferenceAsync(reference);

        Assert.NotNull(loaded);
        Assert.Equal(123.45m, loaded.BillAmount.Amount);
        Assert.Equal(19.99m, loaded.Fee.Amount);
        Assert.Equal(143.44m, loaded.Total.Amount);
        Assert.Equal("EGP", loaded.BillAmount.Currency);
    }

    [SqlServerFact]
    public async Task History_EqualTimestamps_PreservesOrderBySequence()
    {
        var reference = $"PL-SEQ-{Guid.NewGuid():N}"[..24];
        var payment = Payment.Create(reference, 103L, "TOPUPNET", $"idem-{Guid.NewGuid():N}", Money.Egp(50m), Money.Egp(1m), T0);
        payment.ApproveAndHoldFunds(T0);
        payment.SendToBiller(T0);
        payment.ApplyBillerSuccess(T0);

        await using (var writeScope = fixture.CreateScope())
        {
            var repo = writeScope.ServiceProvider.GetRequiredService<IPaymentRepository>();
            await repo.AddAsync(payment);
            await repo.SaveChangesAsync();
        }

        await using var readScope = fixture.CreateScope();
        var readRepo = readScope.ServiceProvider.GetRequiredService<IPaymentRepository>();
        var loaded = await readRepo.GetByReferenceAsync(reference);

        Assert.NotNull(loaded);
        Assert.Equal(
            new[] { PaymentStatus.Initiated, PaymentStatus.FundsHeld, PaymentStatus.SentToBiller, PaymentStatus.Completed },
            loaded.History.Select(h => h.To));
    }

    [SqlServerFact]
    public async Task DuplicateReference_IsRejectedByDatabase()
    {
        var reference = $"PL-DUPREF-{Guid.NewGuid():N}"[..24];
        var first = Payment.Create(reference, 201L, "ELECTROCO", $"idem-1-{Guid.NewGuid():N}", Money.Egp(10m), Money.Egp(2.50m), T0);
        var second = Payment.Create(reference, 202L, "ELECTROCO", $"idem-2-{Guid.NewGuid():N}", Money.Egp(10m), Money.Egp(2.50m), T0);

        await using (var scope1 = fixture.CreateScope())
        {
            var repo1 = scope1.ServiceProvider.GetRequiredService<IPaymentRepository>();
            await repo1.AddAsync(first);
            await repo1.SaveChangesAsync();
        }

        await using var scope2 = fixture.CreateScope();
        var repo2 = scope2.ServiceProvider.GetRequiredService<IPaymentRepository>();
        await repo2.AddAsync(second);

        await Assert.ThrowsAsync<DbUpdateException>(() => repo2.SaveChangesAsync());
    }

    [SqlServerFact]
    public async Task DuplicateIdempotencyKey_SameCustomerRejected_DifferentCustomerAllowed()
    {
        var sharedKey = $"idem-shared-{Guid.NewGuid():N}";
        var first = Payment.Create($"PL-ID1-{Guid.NewGuid():N}"[..24], 301L, "AQUACO", sharedKey, Money.Egp(20m), Money.Egp(2.50m), T0);
        var sameCustomer = Payment.Create($"PL-ID2-{Guid.NewGuid():N}"[..24], 301L, "AQUACO", sharedKey, Money.Egp(20m), Money.Egp(2.50m), T0);
        var otherCustomer = Payment.Create($"PL-ID3-{Guid.NewGuid():N}"[..24], 302L, "AQUACO", sharedKey, Money.Egp(20m), Money.Egp(2.50m), T0);

        await using (var scope1 = fixture.CreateScope())
        {
            var repo1 = scope1.ServiceProvider.GetRequiredService<IPaymentRepository>();
            await repo1.AddAsync(first);
            await repo1.SaveChangesAsync();
        }

        await using (var scope2 = fixture.CreateScope())
        {
            var repo2 = scope2.ServiceProvider.GetRequiredService<IPaymentRepository>();
            await repo2.AddAsync(sameCustomer);
            await Assert.ThrowsAsync<DuplicatePaymentException>(() => repo2.SaveChangesAsync());
        }

        await using var scope3 = fixture.CreateScope();
        var repo3 = scope3.ServiceProvider.GetRequiredService<IPaymentRepository>();
        await repo3.AddAsync(otherCustomer);
        await repo3.SaveChangesAsync();

        var loaded = await repo3.GetByIdempotencyKeyAsync(302L, sharedKey);
        Assert.NotNull(loaded);
        Assert.Equal(otherCustomer.Reference, loaded.Reference);
    }

    [SqlServerFact]
    public async Task ConcurrentUpdate_TwoContexts_SecondThrowsPaymentConcurrencyException()
    {
        var reference = $"PL-CONC-{Guid.NewGuid():N}"[..24];
        var initial = CreateInStatus(reference, 401L, $"idem-{Guid.NewGuid():N}", PaymentStatus.SentToBiller);

        await using (var seedScope = fixture.CreateScope())
        {
            var seedRepo = seedScope.ServiceProvider.GetRequiredService<IPaymentRepository>();
            await seedRepo.AddAsync(initial);
            await seedRepo.SaveChangesAsync();
        }

        await using var scope1 = fixture.CreateScope();
        await using var scope2 = fixture.CreateScope();
        var repo1 = scope1.ServiceProvider.GetRequiredService<IPaymentRepository>();
        var repo2 = scope2.ServiceProvider.GetRequiredService<IPaymentRepository>();

        var p1 = await repo1.GetByReferenceAsync(reference);
        var p2 = await repo2.GetByReferenceAsync(reference);
        Assert.NotNull(p1);
        Assert.NotNull(p2);

        p1.ApplyBillerSuccess(T0.AddMinutes(1));
        await repo1.SaveChangesAsync();

        p2.ApplyBillerRefusal("Timed out", T0.AddMinutes(2));
        await Assert.ThrowsAsync<PaymentConcurrencyException>(() => repo2.SaveChangesAsync());
    }

    [SqlServerFact]
    public async Task Resolver_EndToEnd_HandlesAppliedAlreadyFinalNotFoundInvalidAndParallel()
    {
        var refApplied = $"PL-RA-{Guid.NewGuid():N}"[..24];
        var refInvalid = $"PL-RI-{Guid.NewGuid():N}"[..24];
        var refParallel = $"PL-RP-{Guid.NewGuid():N}"[..24];

        await using (var seedScope = fixture.CreateScope())
        {
            var repo = seedScope.ServiceProvider.GetRequiredService<IPaymentRepository>();
            await repo.AddAsync(CreateInStatus(refApplied, 501L, $"idem-1-{Guid.NewGuid():N}", PaymentStatus.SentToBiller));
            await repo.AddAsync(CreateInStatus(refInvalid, 502L, $"idem-2-{Guid.NewGuid():N}", PaymentStatus.FundsHeld));
            await repo.AddAsync(CreateInStatus(refParallel, 503L, $"idem-3-{Guid.NewGuid():N}", PaymentStatus.Unknown));
            await repo.SaveChangesAsync();
        }

        await using (var scope = fixture.CreateScope())
        {
            var resolver = scope.ServiceProvider.GetRequiredService<IPaymentResolver>();

            var applied = await resolver.ResolveAsync(new ResolvePaymentCommand(refApplied, ResolutionOutcome.BillerPaid, ResolutionSource.Callback, "EXT-1", null));
            var alreadyFinal = await resolver.ResolveAsync(new ResolvePaymentCommand(refApplied, ResolutionOutcome.BillerPaid, ResolutionSource.Callback, "EXT-1", null));
            var notFound = await resolver.ResolveAsync(new ResolvePaymentCommand("PL-NO-SUCH-REF", ResolutionOutcome.BillerPaid, ResolutionSource.Callback, null, null));
            var invalid = await resolver.ResolveAsync(new ResolvePaymentCommand(refInvalid, ResolutionOutcome.BillerPaid, ResolutionSource.StatusRetry, null, null));

            Assert.Equal(ResolveStatus.Applied, applied.Status);
            Assert.Equal(ResolveStatus.AlreadyFinal, alreadyFinal.Status);
            Assert.Equal(ResolveStatus.PaymentNotFound, notFound.Status);
            Assert.Equal(ResolveStatus.InvalidTransition, invalid.Status);
        }

        await using var parScope1 = fixture.CreateScope();
        await using var parScope2 = fixture.CreateScope();
        var parResolver1 = parScope1.ServiceProvider.GetRequiredService<IPaymentResolver>();
        var parResolver2 = parScope2.ServiceProvider.GetRequiredService<IPaymentResolver>();
        var parCmd = new ResolvePaymentCommand(refParallel, ResolutionOutcome.BillerPaid, ResolutionSource.Callback, "EXT-PAR", null);

        var parResults = await Task.WhenAll(
            Task.Run(() => parResolver1.ResolveAsync(parCmd)),
            Task.Run(() => parResolver2.ResolveAsync(parCmd)));

        Assert.Single(parResults, r => r.Status == ResolveStatus.Applied);
        Assert.Single(parResults, r => r.Status == ResolveStatus.AlreadyFinal);
    }
}
