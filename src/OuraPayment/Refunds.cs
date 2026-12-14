using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace OuraPayment;

/// <summary>Refunds of a succeeded payment.</summary>
public class Refunds
{
    private readonly OuraClient _client;

    internal Refunds(OuraClient client) => _client = client;

    /// <summary>
    /// Refund part or all of a succeeded payment (amount in paisa). A random Idempotency-Key is used if you pass
    /// null, so an automatic retry never refunds twice.
    /// </summary>
    public Task<JsonElement> CreateAsync(
        string paymentId,
        long amount,
        string? reason = null,
        string? idempotencyKey = null,
        CancellationToken ct = default)
    {
        var body = new Dictionary<string, object?> { ["amount"] = amount };
        if (reason is not null)
        {
            body["reason"] = reason;
        }
        return _client.RequestAsync(
            HttpMethod.Post,
            $"/v1/payments/{Uri.EscapeDataString(paymentId)}/refunds",
            null,
            body,
            idempotencyKey ?? Guid.NewGuid().ToString(),
            ct);
    }

    /// <summary>{"data": [...]} with the payment's refunds.</summary>
    public Task<JsonElement> ListAsync(string paymentId, CancellationToken ct = default)
        => _client.RequestAsync(HttpMethod.Get, $"/v1/payments/{Uri.EscapeDataString(paymentId)}/refunds", null, null, null, ct);
}
