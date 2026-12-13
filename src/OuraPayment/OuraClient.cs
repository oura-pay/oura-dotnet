using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace OuraPayment;

/// <summary>Server-side OuraPayment client. It holds your secret key: never use it in a browser or app.</summary>
public class OuraClient
{
    private const string DefaultBaseUrl = "https://api.ourapayment.com";
    private const string Version = "0.1.0";

    private readonly string _apiKey;
    private readonly string _baseUrl;
    private readonly int _maxRetries;
    private readonly HttpClient _http;

    public Payments Payments { get; }
    public Refunds Refunds { get; }

    /// <summary>Tests set this to 0 so retries don't wait.</summary>
    internal static int BackoffUnitMs = 1000;

    public OuraClient(string apiKey, string? baseUrl = null, HttpClient? httpClient = null, int maxRetries = 2)
    {
        if (string.IsNullOrEmpty(apiKey))
        {
            throw new OuraException("VALIDATION_ERROR", "An API key (sk_test_... or sk_live_...) is required", 0);
        }

        var resolved = (baseUrl ?? DefaultBaseUrl).TrimEnd('/');
        if (!resolved.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            && !resolved.StartsWith("http://localhost", StringComparison.OrdinalIgnoreCase)
            && !resolved.StartsWith("http://127.0.0.1", StringComparison.OrdinalIgnoreCase))
        {
            throw new OuraException("VALIDATION_ERROR", "baseUrl must use https (localhost may use http)", 0);
        }

        _apiKey = apiKey;
        _baseUrl = resolved;
        _maxRetries = maxRetries;
        _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        Payments = new Payments(this);
        Refunds = new Refunds(this);
    }

    internal async Task<JsonElement> RequestAsync(
        HttpMethod method,
        string path,
        string? query,
        object? body,
        string? idempotencyKey,
        CancellationToken ct)
    {
        var url = _baseUrl + path + (string.IsNullOrEmpty(query) ? "" : "?" + query);
        string? payload = body is null ? null : JsonSerializer.Serialize(body);

        // Retrying is safe only when the server can tell a retry from a new request.
        var retryable = method == HttpMethod.Get || idempotencyKey is not null;
        OuraException? lastErr = null;
        for (var attempt = 0; attempt <= _maxRetries; attempt++)
        {
            using var request = new HttpRequestMessage(method, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.UserAgent.ParseAdd($"ourapayment-dotnet/{Version}");
            if (payload is not null)
            {
                request.Content = new StringContent(payload, Encoding.UTF8, "application/json");
            }
            if (idempotencyKey is not null)
            {
                request.Headers.Add("Idempotency-Key", idempotencyKey);
            }

            try
            {
                using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
                var text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

                if (response.IsSuccessStatusCode)
                {
                    if (string.IsNullOrEmpty(text))
                    {
                        using var empty = JsonDocument.Parse("{}");
                        return empty.RootElement.Clone();
                    }
                    using var doc = JsonDocument.Parse(text);
                    return doc.RootElement.Clone();
                }

                var status = (int)response.StatusCode;
                var requestId = response.Headers.TryGetValues("x-request-id", out var values)
                    ? string.Join(",", values)
                    : null;
                var err = ToError(status, text, requestId);

                if (retryable && (response.StatusCode == HttpStatusCode.TooManyRequests || status >= 500) && attempt < _maxRetries)
                {
                    lastErr = err;
                    await Task.Delay(BackoffMs(attempt), ct).ConfigureAwait(false);
                    continue;
                }
                throw err;
            }
            catch (OuraException)
            {
                throw;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                lastErr = new OuraException("CONNECTION_ERROR", e.Message, 0);
                if (retryable && attempt < _maxRetries)
                {
                    await Task.Delay(BackoffMs(attempt), ct).ConfigureAwait(false);
                    continue;
                }
                throw lastErr;
            }
        }

        throw lastErr ?? new OuraException("CONNECTION_ERROR", "Request failed", 0);
    }

    private static OuraException ToError(int status, string text, string? requestId)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.TryGetProperty("error", out var error))
            {
                var code = error.TryGetProperty("code", out var c) ? c.GetString() ?? "INTERNAL" : "INTERNAL";
                var message = error.TryGetProperty("message", out var m) ? m.GetString() ?? $"HTTP {status}" : $"HTTP {status}";
                object? details = error.TryGetProperty("details", out var d) ? d.Clone() : null;
                return new OuraException(code, message, status, details, requestId);
            }
        }
        catch (JsonException)
        {
            // fall through
        }
        return new OuraException("INTERNAL", $"HTTP {status}", status, null, requestId);
    }

    private static int BackoffMs(int attempt) => (int)Math.Min((long)BackoffUnitMs * (1L << attempt), 4L * BackoffUnitMs);
}
