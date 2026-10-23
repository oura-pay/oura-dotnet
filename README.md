# Oura (.NET)

Official Oura payment gateway SDK for .NET (net8.0). Server-side — holds your
secret key. JSON via the built-in `System.Text.Json` (no third-party deps).

```bash
dotnet add package Oura
```

## Accept a payment

```csharp
using Oura;

var oura = new OuraClient(Environment.GetEnvironmentVariable("OURA_SECRET_KEY")!);

var payment = await oura.Payments.CreateAsync(new Dictionary<string, object?>
{
    ["amount"] = 1000,                          // paisa -> NPR 10.00
    ["methods"] = new[] { "esewa", "khalti" },
    ["return_url"] = "https://shop.example.com/return",
});

var checkoutUrl = payment.GetProperty("checkout_url").GetString(); // hosted checkout
```

For dev: `new OuraClient(key, baseUrl: "http://localhost:8080")`.

An `Idempotency-Key` is generated automatically; pass your own:

```csharp
await oura.Payments.CreateAsync(parameters, idempotencyKey: $"order_{orderId}");
```

Other calls: `RetrieveAsync(id)`, `ListAsync(20)`, `CancelAsync(id)`, `BalanceAsync()`.

## Verify webhooks (ASP.NET Core)

```csharp
app.MapPost("/webhooks/oura", async (HttpRequest req) =>
{
    using var reader = new StreamReader(req.Body);
    var raw = await reader.ReadToEndAsync();            // RAW body
    var sig = req.Headers["X-Oura-Signature"].ToString();

    try
    {
        var ev = Webhooks.ConstructEvent(raw, sig, Environment.GetEnvironmentVariable("OURA_WEBHOOK_SECRET")!);
        if (ev.GetProperty("type").GetString() == "payment.succeeded")
        {
            // fulfil — ev.GetProperty("data").GetProperty("payment_id")
        }
        return Results.Ok();
    }
    catch (OuraException)
    {
        return Results.BadRequest();
    }
});
```

`Webhooks.Verify(raw, header, secret, 300)` returns a bool. Both use
`CryptographicOperations.FixedTimeEquals` and reject stale timestamps.

## Errors

`OuraException` exposes `Code`, `Status`, and `Message`.

## Test

```bash
dotnet test
```
