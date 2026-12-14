using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using OuraPayment;
using Xunit;

namespace OuraPayment.Tests;

public class SdkTests
{
    private const string Secret = "whsec_test_secret_key_123456789";

    private static string Sign(string payload, long ts, string secret = Secret)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes($"{ts}.{payload}"));
        return $"t={ts},v1={Convert.ToHexString(hash).ToLowerInvariant()}";
    }

    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    [Fact]
    public void AcceptsValidFresh()
    {
        var payload = "{\"id\":\"evt_1\"}";
        Assert.True(Webhooks.Verify(payload, Sign(payload, Now), Secret));
    }

    [Fact]
    public void RejectsTampered()
    {
        var payload = "{\"id\":\"evt_1\"}";
        var header = Sign(payload, Now);
        Assert.False(Webhooks.Verify(payload + " ", header, Secret));
    }

    [Fact]
    public void RejectsWrongSecret()
        => Assert.False(Webhooks.Verify("{}", Sign("{}", Now), "wrong"));

    [Fact]
    public void RejectsExpired()
        => Assert.False(Webhooks.Verify("{}", Sign("{}", Now - 600), Secret));

    [Fact]
    public void RejectsMalformed()
    {
        Assert.False(Webhooks.Verify("{}", "garbage", Secret));
        Assert.False(Webhooks.Verify("{}", "", Secret));
    }

    [Fact]
    public void ConstructEventParses()
    {
        var payload = "{\"id\":\"evt_9\",\"type\":\"payment.failed\"}";
        var ev = Webhooks.ConstructEvent(payload, Sign(payload, Now), Secret);
        Assert.Equal("evt_9", ev.GetProperty("id").GetString());
    }

    [Fact]
    public void ConstructEventThrowsOnBadSignature()
        => Assert.Throws<OuraException>(() => Webhooks.ConstructEvent("{}", "t=1,v1=deadbeef", Secret));

    [Fact]
    public void AcceptsAnyV1DuringRotation()
    {
        var p = "{\"id\":\"evt_2\"}";
        var good = Sign(p, Now).Split("v1=")[1];
        var other = Sign(p, Now, "whsec_other").Split("v1=")[1];
        Assert.True(Webhooks.Verify(p, $"t={Now},v1={other},v1={good}", Secret));
        Assert.True(Webhooks.Verify(p, $"t={Now},v1={good},v1={other}", Secret));
        Assert.False(Webhooks.Verify(p, $"t={Now},v1={other}", Secret));
    }

    // --- Return URL

    private static Dictionary<string, string> SignedReturn(Dictionary<string, string>? over = null)
    {
        var p = new Dictionary<string, string>
        {
            ["payment_id"] = "pay_1", ["status"] = "succeeded", ["amount"] = "12550", ["currency"] = "NPR",
            ["method"] = "esewa", ["reference"] = "order 42", ["timestamp"] = Now.ToString(),
        };
        foreach (var kv in over ?? new()) p[kv.Key] = kv.Value;
        var canonical = string.Join("|", new[] { "payment_id", "status", "amount", "currency", "method", "reference", "timestamp" }
            .Select(k => p.TryGetValue(k, out var v) ? v : ""));
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(Secret));
        p["signature"] = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
        return p;
    }

    private static string Query(Dictionary<string, string> p)
        => "?" + string.Join("&", p.Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));

    [Fact]
    public void ReturnSignature()
    {
        Assert.True(Returns.Verify(SignedReturn(), Secret));
        Assert.True(Returns.Verify(Query(SignedReturn()), Secret), "raw query string, with an escaped space");
        Assert.True(Returns.Verify(Query(SignedReturn()).Replace("%20", "+"), Secret), "+ means space");
        var noRef = SignedReturn(new() { ["method"] = "", ["reference"] = "" });
        noRef.Remove("method");
        noRef.Remove("reference");
        Assert.True(Returns.Verify(noRef, Secret), "missing method/reference sign as empty");
        var changed = SignedReturn();
        changed["status"] = "failed";
        Assert.False(Returns.Verify(changed, Secret));
        Assert.False(Returns.Verify(SignedReturn(), "whsec_wrong"));
        Assert.False(Returns.Verify(SignedReturn(new() { ["timestamp"] = (Now - 3600).ToString() }), Secret));
        Assert.False(Returns.Verify(Query(SignedReturn()) + "&status=succeeded", Secret), "repeated parameter");
    }

    // --- Client against a fake HTTP handler

    private sealed class Seen
    {
        public HttpMethod Method = HttpMethod.Get;
        public string Uri = "";
        public string Body = "";
        public System.Net.Http.Headers.HttpRequestHeaders Headers = null!;
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        public readonly List<Seen> Seen = new();
        public readonly Queue<(int Status, string Body, string? RequestId)> Replies = new();
        private (int, string, string?) _last;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Seen.Add(new Seen
            {
                Method = request.Method,
                Uri = request.RequestUri!.PathAndQuery,
                Body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct),
                Headers = request.Headers,
            });
            if (Replies.Count > 0) _last = Replies.Dequeue();
            var (status, body, requestId) = _last;
            var response = new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            if (requestId is not null) response.Headers.Add("X-Request-Id", requestId);
            return response;
        }
    }

    private static (OuraClient, FakeHandler) Client(params (int, string, string?)[] replies)
    {
        OuraClient.BackoffUnitMs = 0;
        var handler = new FakeHandler();
        foreach (var r in replies) handler.Replies.Enqueue(r);
        return (new OuraClient("sk_test_abc", "http://localhost:9", new HttpClient(handler)), handler);
    }

    [Fact]
    public async Task CreateSendsKeyIdempotencyAndBody()
    {
        var (oura, h) = Client((201, "{\"id\":\"pay_1\"}", null));
        var p = await oura.Payments.CreateAsync(new Dictionary<string, object?> { ["amount"] = 5000, ["methods"] = new[] { "esewa" } }, "order-1");
        Assert.Equal("pay_1", p.GetProperty("id").GetString());
        var s = h.Seen[0];
        Assert.Equal(HttpMethod.Post, s.Method);
        Assert.Equal("/v1/payments", s.Uri);
        Assert.Equal("Bearer sk_test_abc", s.Headers.Authorization!.ToString());
        Assert.Equal("order-1", s.Headers.GetValues("Idempotency-Key").Single());
        Assert.StartsWith("ourapayment-dotnet/", s.Headers.UserAgent.ToString());
        Assert.Equal("{\"amount\":5000,\"methods\":[\"esewa\"]}", s.Body);
    }

    [Fact]
    public async Task ErrorsCarryCodeStatusDetailsAndRequestId()
    {
        var (oura, _) = Client((400, "{\"error\":{\"code\":\"VALIDATION_ERROR\",\"message\":\"bad\",\"details\":{\"field\":\"amount\"}}}", "req_9"));
        var e = await Assert.ThrowsAsync<OuraException>(() => oura.Payments.RetrieveAsync("pay_x"));
        Assert.Equal("VALIDATION_ERROR", e.Code);
        Assert.Equal(400, e.Status);
        Assert.Equal("req_9", e.RequestId);
        Assert.Equal("amount", ((JsonElement)e.Details!).GetProperty("field").GetString());
    }

    [Fact]
    public async Task GetIsRetriedCancelIsNot()
    {
        var (oura, h) = Client((503, "{}", null), (200, "{\"data\":[],\"has_more\":false}", null));
        var page = await oura.Payments.ListAsync(5);
        Assert.False(page.GetProperty("has_more").GetBoolean());
        Assert.Equal(2, h.Seen.Count);
        Assert.Equal("/v1/payments?limit=5", h.Seen[1].Uri);

        var (oura2, h2) = Client((503, "{}", null));
        await Assert.ThrowsAsync<OuraException>(() => oura2.Payments.CancelAsync("pay_1"));
        Assert.Single(h2.Seen);
    }

    [Fact]
    public async Task Refunds()
    {
        var (oura, h) = Client((201, "{\"id\":\"rf_1\"}", null), (200, "{\"data\":[]}", null));
        var rf = await oura.Refunds.CreateAsync("pay_1", 1000, "damaged");
        Assert.Equal("rf_1", rf.GetProperty("id").GetString());
        var s = h.Seen[0];
        Assert.Equal("/v1/payments/pay_1/refunds", s.Uri);
        Assert.True(s.Headers.GetValues("Idempotency-Key").Single().Length >= 8);
        Assert.Equal("{\"amount\":1000,\"reason\":\"damaged\"}", s.Body);
        Assert.Equal(0, (await oura.Refunds.ListAsync("pay_1")).GetProperty("data").GetArrayLength());
    }

    [Fact]
    public void PlainHttpRefused()
        => Assert.Throws<OuraException>(() => new OuraClient("sk_test_abc", "http://api.example.com"));
}
