using System.Net;
using System.Net.Http.Json;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

using PayLink.Application.Accounts;
using PayLink.Application.Wallets;
using PayLink.Domain.Wallets;
using PayLink.Infrastructure.Accounts;
using PayLink.Infrastructure.Persistence;
using PayLink.IntegrationTests.Payments;

namespace PayLink.IntegrationTests.Accounts;

public sealed class CustomerRegistrationIntegrationTests(PaymentPersistenceFixture fixture)
    : IClassFixture<PaymentPersistenceFixture>
{
    // A unique valid Egyptian mobile per test, so tests sharing the database never collide.
    private static string NewPhone() => "010" + Random.Shared.Next(0, 100_000_000).ToString("D8");

    [SqlServerFact]
    public async Task Register_StoresAccountBasicProfileAndCustomerWallet()
    {
        var phone = NewPhone();
        RegistrationResult result;

        await using (var scope = fixture.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<ICustomerRegistrationService>();
            result = await service.RegisterAsync(new RegisterCustomerCommand("Mona Adel", phone, "mona@example.com"));
        }

        Assert.Equal(RegistrationStatus.Registered, result.Status);

        await using var readScope = fixture.CreateScope();
        var account = await readScope.ServiceProvider.GetRequiredService<IAccountRepository>().GetAsync(result.UserId!.Value);
        var wallet = await readScope.ServiceProvider.GetRequiredService<IWalletRepository>().GetAsync(result.WalletId!.Value);

        Assert.NotNull(account);
        Assert.Equal("+2" + phone, account.Phone);
        Assert.Equal(VerificationLevel.Basic, account.CustomerProfile!.VerificationLevel);
        Assert.NotNull(wallet);
        Assert.Equal(account.UserId, wallet.OwnerAccountId);
        Assert.Equal(WalletOwnerType.Customer, wallet.OwnerType);
        Assert.Equal(0m, wallet.AvailableBalance.Amount);
    }

    [SqlServerFact]
    public async Task Register_SamePhoneTwice_SecondIsPhoneTaken()
    {
        var phone = NewPhone();

        await using var scope = fixture.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<ICustomerRegistrationService>();

        var first = await service.RegisterAsync(new RegisterCustomerCommand("Mona", phone, null));
        var second = await service.RegisterAsync(new RegisterCustomerCommand("Someone Else", "+2" + phone, null));

        Assert.Equal(RegistrationStatus.Registered, first.Status);
        Assert.Equal(RegistrationStatus.PhoneTaken, second.Status);
    }

    [SqlServerFact]
    public async Task Register_SamePhoneAtTheSameMoment_ExactlyOneSucceeds()
    {
        var phone = NewPhone();

        await using var scopeA = fixture.CreateScope();
        await using var scopeB = fixture.CreateScope();
        var serviceA = scopeA.ServiceProvider.GetRequiredService<ICustomerRegistrationService>();
        var serviceB = scopeB.ServiceProvider.GetRequiredService<ICustomerRegistrationService>();

        var results = await Task.WhenAll(
            Task.Run(() => serviceA.RegisterAsync(new RegisterCustomerCommand("A", phone, null))),
            Task.Run(() => serviceB.RegisterAsync(new RegisterCustomerCommand("B", phone, null))));

        Assert.Single(results, r => r.Status == RegistrationStatus.Registered);
        Assert.Single(results, r => r.Status == RegistrationStatus.PhoneTaken);
    }

    [SqlServerFact]
    public async Task Ports_ReadLevelAndPhoneFromTheAccount_UnknownUserGetsDefaults()
    {
        var phone = NewPhone();
        long userId;

        await using (var scope = fixture.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<ICustomerRegistrationService>();
            userId = (await service.RegisterAsync(new RegisterCustomerCommand("Mona", phone, null))).UserId!.Value;
        }

        await using var readScope = fixture.CreateScope();
        var levels = new AccountVerificationLevelPort(readScope.ServiceProvider.GetRequiredService<PayLinkDbContext>());
        var contacts = new AccountCustomerContactPort(readScope.ServiceProvider.GetRequiredService<IServiceScopeFactory>());

        Assert.Equal(VerificationLevel.Basic, await levels.GetVerificationLevelAsync(userId));
        Assert.Equal("+2" + phone, await contacts.GetPhoneAsync(userId));

        Assert.Equal(VerificationLevel.Basic, await levels.GetVerificationLevelAsync(987_654_321));
        Assert.Null(await contacts.GetPhoneAsync(987_654_321));
    }

    [SqlServerFact]
    public async Task Api_RegisterThenGet_Returns201AndTheCustomer_DuplicateIs409_InvalidIs400()
    {
        await using var factory = new WebApplicationFactory<global::Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:Default", fixture.ConnectionString);
        });
        using var client = factory.CreateClient();
        var phone = NewPhone();

        var created = await client.PostAsJsonAsync("/api/customers", new { fullName = "Mona Adel", phone });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var body = await created.Content.ReadFromJsonAsync<RegisterResponse>();
        Assert.NotNull(body);
        Assert.Equal("Basic", body.VerificationLevel);
        Assert.True(body.WalletId > 0);

        var fetched = await client.GetFromJsonAsync<CustomerResponse>(created.Headers.Location);
        Assert.NotNull(fetched);
        Assert.Equal(body.UserId, fetched.UserId);
        Assert.Equal("+2" + phone, fetched.Phone);
        Assert.Equal("Basic", fetched.VerificationLevel);

        var balance = await client.GetAsync($"/api/wallets/{body.WalletId}/balance");
        Assert.Equal(HttpStatusCode.OK, balance.StatusCode);

        var duplicate = await client.PostAsJsonAsync("/api/customers", new { fullName = "Other", phone });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var invalid = await client.PostAsJsonAsync("/api/customers", new { fullName = "Mona", phone = "123" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    private sealed record RegisterResponse(long UserId, long WalletId, string VerificationLevel);
    private sealed record CustomerResponse(long UserId, string FullName, string Phone, string VerificationLevel);
}