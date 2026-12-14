using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace OuraPayment;

/// <summary>Payments: create one, send the customer to its checkout_url, confirm with the webhook.</summary>
public class Payments
{
    private readonly OuraClient _client;

    internal Payments(OuraClient client) => _client = client;

    /// <summary>
    /// Create a payment. parameters: amount (paisa), methods (esewa, khalti, fonepay) and optional currency,
    /// reference, description, metadata, return_url, expires_in. A random Idempotency-Key is used if you pass
    /// null (pass your order ID to make a retry return the same payment).
    /// </summary>
    public Task<JsonElement> CreateAsync(
        IDictionary<string, object?> parameters,
        string? idempotencyKey = null,
        CancellationToken ct = default)
        => _client.RequestAsync(
            HttpMethod.Post,
            "/v1/payments",
            null,
            parameters,
            idempotencyKey ?? Guid.NewGuid().ToString(),
            ct);

    public Task<JsonElement> RetrieveAsync(string id, CancellationToken ct = default)
        => _client.RequestAsync(HttpMethod.Get, $"/v1/payments/{Uri.EscapeDataString(id)}", null, null, null, ct);

    /// <summary>One page: {"data": [...], "has_more": bool}. Pass the last ID as startingAfter.</summary>
    public Task<JsonElement> ListAsync(int? limit = null, string? startingAfter = null, CancellationToken ct = default)
    {
        var query = new List<string>();
        if (limit.HasValue)
        {
            query.Add($"limit={limit.Value}");
        }
        if (!string.IsNullOrEmpty(startingAfter))
        {
            query.Add($"starting_after={Uri.EscapeDataString(startingAfter)}");
        }
        return _client.RequestAsync(HttpMethod.Get, "/v1/payments", string.Join("&", query), null, null, ct);
    }

    /// <summary>Cancel a payment that is not paid yet (status created or pending).</summary>
    public Task<JsonElement> CancelAsync(string id, CancellationToken ct = default)
        => _client.RequestAsync(HttpMethod.Post, $"/v1/payments/{Uri.EscapeDataString(id)}/cancel", null, null, null, ct);
}
