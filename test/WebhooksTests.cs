using System;
using System.Security.Cryptography;
using System.Text;
using Oura;
using Xunit;

namespace Oura.Tests;

public class WebhooksTests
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
}
