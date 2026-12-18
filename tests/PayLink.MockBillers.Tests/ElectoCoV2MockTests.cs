using System.Net;
using System.Security.Cryptography;
using System.Text;

using Xunit;

namespace PayLink.MockBillers.Tests;

public class ElectroCoV2MockTests : IClassFixture<MockBillersFactory>, IAsyncLifetime
{
    private readonly HttpClient _client;
    public ElectroCoV2MockTests(MockBillersFactory f) => _client = f.CreateClient();
    public Task InitializeAsync() => _client.PostAsync("/admin/reset", null);
    public Task DisposeAsync() => Task.CompletedTask;

    private static HttpRequestMessage Signed(HttpMethod m, string path, string body = "", string secret = "dev-electroco-secret")
    {
        var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var data = Encoding.UTF8.GetBytes($"{m.Method}\n{path}\n{ts}\n{body}");
        var sig = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), data)).ToLowerInvariant();
        var req = new HttpRequestMessage(m, path);
        if (body != "") req.Content = new StringContent(body, Encoding.UTF8, "application/json");
        req.Headers.Add("X-Timestamp", ts);
        req.Headers.Add("X-Signature", sig);
        return req;
    }

    [Fact]
    public async Task Unsigned_request_is_401() =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/electroco/v2/customers/1000001/bill")).StatusCode);

    [Fact]
    public async Task Wrong_secret_is_401()
    {
        var res = await _client.SendAsync(Signed(HttpMethod.Get, "/electroco/v2/customers/1000001/bill", secret: "nope"));
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Signed_inquiry_returns_piasters()
    {
        var res = await _client.SendAsync(Signed(HttpMethod.Get, "/electroco/v2/customers/1000001/bill"));
        Assert.Contains("35000", await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Signed_payment_is_stored_in_pounds()
    {
        var body = """{"idempotencyKey":"V2-1","meterNo":"1000001","amountPiasters":35000}""";
        var res = await _client.SendAsync(Signed(HttpMethod.Post, "/electroco/v2/transactions", body));
        Assert.Contains("SETTLED", await res.Content.ReadAsStringAsync());
        Assert.Contains("350", await _client.GetStringAsync("/admin/payments?biller=electroco"));
    }
}