using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace OuraPayment;

public static class Webhooks
{
    public const long DefaultToleranceSeconds = 300;

    /// <summary>
    /// Returns true only if the signature is valid AND fresh. Uses
    /// CryptographicOperations.FixedTimeEquals (constant time) and rejects
    /// timestamps outside the tolerance window. Fails closed. <paramref name="payload"/>
    /// must be the raw request body.
    /// </summary>
    public static bool Verify(string payload, string signatureHeader, string secret, long toleranceSeconds = DefaultToleranceSeconds)
    {
        if (string.IsNullOrEmpty(payload) || string.IsNullOrEmpty(signatureHeader) || string.IsNullOrEmpty(secret))
        {
            return false;
        }

        // t=<unix>,v1=<hex>[,v1=<hex>...]: one v1 per secret while a secret is being rotated.
        string? timestampStr = null;
        var presented = new System.Collections.Generic.List<string>();
        foreach (var segment in signatureHeader.Split(','))
        {
            var idx = segment.IndexOf('=');
            if (idx <= 0)
            {
                continue;
            }

            var key = segment[..idx].Trim();
            var value = segment[(idx + 1)..].Trim();
            if (key == "t")
            {
                timestampStr = value;
            }
            else if (key == "v1" && value.Length > 0)
            {
                presented.Add(value);
            }
        }

        if (string.IsNullOrEmpty(timestampStr) || presented.Count == 0)
        {
            return false;
        }

        if (!long.TryParse(timestampStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var timestamp) || timestamp == 0)
        {
            return false;
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (Math.Abs(now - timestamp) > toleranceSeconds)
        {
            return false;
        }

        var expected = Encoding.UTF8.GetBytes(ComputeHmacHex(secret, $"{timestamp}.{payload}"));
        foreach (var signature in presented)
        {
            if (CryptographicOperations.FixedTimeEquals(expected, Encoding.UTF8.GetBytes(signature)))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Verify and parse a webhook. Throws <see cref="OuraException"/> on failure.
    /// </summary>
    public static JsonElement ConstructEvent(string payload, string signatureHeader, string secret, long toleranceSeconds = DefaultToleranceSeconds)
    {
        if (!Verify(payload, signatureHeader, secret, toleranceSeconds))
        {
            throw new OuraException("INVALID_SIGNATURE", "Webhook signature verification failed", 400);
        }

        using var doc = JsonDocument.Parse(payload);
        return doc.RootElement.Clone();
    }

    internal static string ComputeHmacHex(string secret, string message)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(message));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
