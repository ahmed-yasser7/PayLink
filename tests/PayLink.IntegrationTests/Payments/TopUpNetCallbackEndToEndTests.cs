using System.Net;
using System.Net.Http.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

using PayLink.Application.Payments;
using PayLink.Domain.Common;
using PayLink.Domain.Payments;

namespace PayLink.IntegrationTests.Payments;

public class TopUpNetCallbackEndToEndTests(PaymentPersistenceFixture fixture)
    : IClassFixture<PaymentPersistenceFixture>
{
    [SqlServerFact] // Hard case 6
    public async Task DuplicateSuccessCallback_CompletesStoredPaymentOnce()
    {
        var reference = $"PL-HC6-{Guid.NewGuid():N}"[..24];
        var now = DateTimeOffset.UtcNow;
        var payment = Payment.Create(
            reference, 601L, "TOPUPNET", $"idem-{Guid.NewGuid():N}", Money.Egp(50m), Money.Egp(1m), now);
        payment.ApproveAndHoldFunds(now);
        payment.SendToBiller(now);

        await using (var seedScope = fixture.CreateScope())
        {
            var repo = seedScope.ServiceProvider.GetRequiredService<IPaymentRepository>();
            await repo.AddAsync(payment);
            await repo.SaveChangesAsync();
        }

        await using var factory = new WebApplicationFactory<global::Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Default", fixture.ConnectionString);
        });
        using var client = factory.CreateClient();
        var payload = new { reference, status = "success", transactionId = "TN-HC6-1" };

        var first = await client.PostAsJsonAsync("/api/callbacks/topupnet", payload);
        var second = await client.PostAsJsonAsync("/api/callbacks/topupnet", payload);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Contains("applied", await first.Content.ReadAsStringAsync());
        Assert.Contains("ignored", await second.Content.ReadAsStringAsync());

        await using var readScope = fixture.CreateScope();
        var readRepo = readScope.ServiceProvider.GetRequiredService<IPaymentRepository>();
        var loaded = await readRepo.GetByReferenceAsync(reference);

        Assert.NotNull(loaded);
        Assert.Equal(PaymentStatus.Completed, loaded.Status);
        Assert.Single(loaded.History, h => h.To == PaymentStatus.Completed);
    }
}