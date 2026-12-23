using System.Security.Cryptography;
using System.Text;

namespace Bytex.AlgoGuard.Adapters;

/// <summary>HMAC-SHA256 request signing shared by the Binance/Bybit testnet adapters.</summary>
public static class TestnetSigner
{
    public static string HexHmacSha256(string secret, string payload)
    {
        var key = Encoding.UTF8.GetBytes(secret);
        var data = Encoding.UTF8.GetBytes(payload);
        using var hmac = new HMACSHA256(key);
        var hash = hmac.ComputeHash(data);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}

public sealed class TestnetCredentials
{
    public required string ApiKey { get; init; }
    public required string ApiSecret { get; init; }
    public string BaseUrl { get; init; } = string.Empty;
}
