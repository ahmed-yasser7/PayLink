using System.Security.Cryptography;
using System.Text;

namespace PayLink.Infrastructure.Billers.ElectroCo;

/// <summary>ElectroCo v2 request signing: hex HMAC-SHA256 over "METHOD\npath\ntimestamp\nbody".</summary>
public sealed class ElectroCoV2Signer(string secret)
{
    public string Sign(string method, string path, string timestamp, string body)
    {
        var data = Encoding.UTF8.GetBytes($"{method.ToUpperInvariant()}\n{path}\n{timestamp}\n{body}");
        return Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), data)).ToLowerInvariant();
    }
}