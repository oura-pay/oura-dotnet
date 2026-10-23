using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Oura;

public class Payments
{
    private readonly OuraClient _client;

    internal Payments(OuraClient client) => _client = client;

    /// <summary>Create a payment. Auto-generates a UUID Idempotency-Key if null.</summary>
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

    public Task<JsonElement> CancelAsync(string id, CancellationToken ct = default)
        => _client.RequestAsync(HttpMethod.Post, $"/v1/payments/{Uri.EscapeDataString(id)}/cancel", null, null, null, ct);
}
