using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace OuraPayment;

/// <summary>Checks the signed query parameters OuraPayment adds to your return_url.</summary>
public static class Returns
{
    public const long DefaultToleranceSeconds = 600;
    private static readonly string[] Fields = { "payment_id", "status", "amount", "currency", "method", "reference", "timestamp" };

    /// <summary>
    /// Pass the raw query string (ASP.NET Core: <c>Request.QueryString.Value</c>; or <c>Uri.Query</c>) and your
    /// webhook secret. Only trust "status" when this returns true, and still let the webhook mark the order
    /// paid. Find the order by payment_id or reference, never by a parameter you added yourself.
    /// </summary>
    public static bool Verify(string? queryString, string secret, long toleranceSeconds = DefaultToleranceSeconds)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in (queryString ?? "").TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = pair.IndexOf('=');
            var key = Decode(idx < 0 ? pair : pair[..idx]);
            var value = idx < 0 ? "" : Decode(pair[(idx + 1)..]);
            if (!values.TryAdd(key, value) && (Array.IndexOf(Fields, key) >= 0 || key == "signature"))
            {
                return false; // a repeated signed parameter
            }
        }
        return Verify(values, secret, toleranceSeconds);
    }

    /// <summary>Same check for parameters you already have as a dictionary.</summary>
    public static bool Verify(IReadOnlyDictionary<string, string> parameters, string secret, long toleranceSeconds = DefaultToleranceSeconds)
    {
        if (parameters is null || string.IsNullOrEmpty(secret))
        {
            return false;
        }
        string Get(string key) => parameters.TryGetValue(key, out var v) && v is not null ? v : "";

        var signature = Get("signature");
        if (signature.Length == 0
            || !long.TryParse(Get("timestamp"), NumberStyles.None, CultureInfo.InvariantCulture, out var timestamp)
            || timestamp <= 0
            || Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - timestamp) > toleranceSeconds)
        {
            return false;
        }

        var canonical = string.Join("|", Array.ConvertAll(Fields, Get));
        var expected = Encoding.UTF8.GetBytes(Webhooks.ComputeHmacHex(secret, canonical));
        return CryptographicOperations.FixedTimeEquals(expected, Encoding.UTF8.GetBytes(signature));
    }

    private static string Decode(string s) => Uri.UnescapeDataString(s.Replace('+', ' '));
}
