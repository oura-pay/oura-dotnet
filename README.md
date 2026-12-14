# OuraPayment (.NET)

.NET SDK for [OuraPayment](https://ourapayment.com): take eSewa, Khalti and Fonepay payments in Nepal with
one integration. Server-side only: it holds your secret key. Targets .NET 8 and later; no dependencies
(JSON via `System.Text.Json`).

```bash
dotnet add package OuraPayment
```

## Take a payment

```csharp
using OuraPayment;

var oura = new OuraClient(Environment.GetEnvironmentVariable("OURA_SECRET_KEY")!); // sk_test_... or sk_live_...

var payment = await oura.Payments.CreateAsync(new Dictionary<string, object?>
{
    ["amount"] = 125050, // paisa: NPR 1,250.50
    ["methods"] = new[] { "esewa", "khalti", "fonepay" },
    ["reference"] = "order_1234",
    ["return_url"] = "https://shop.example.com/oura/return",
}, idempotencyKey: "order_1234"); // optional: makes a retry return the same payment

return Results.Redirect(payment.GetProperty("checkout_url").GetString()!);
```

Checkout shows only the methods your account can take right now. Through `khalti` the customer can also pay
with connectIPS, mobile banking or a card. Responses are `JsonElement`.

Other calls:

```csharp
await oura.Payments.RetrieveAsync("pay_...");
await oura.Payments.ListAsync(20, "pay_...");   // {"data": [...], "has_more": bool}
await oura.Payments.CancelAsync("pay_...");     // only while not paid

await oura.Refunds.CreateAsync("pay_...", 5000, "damaged item");
await oura.Refunds.ListAsync("pay_...");        // {"data": [...]}
```

## Confirm the payment with the webhook (ASP.NET Core)

The webhook is the reliable confirmation: it arrives even if the customer closes the browser. Verify it
against the **raw** request body.

```csharp
app.MapPost("/webhooks/oura", async (HttpRequest req) =>
{
    using var reader = new StreamReader(req.Body);
    var raw = await reader.ReadToEndAsync();
    try
    {
        var ev = Webhooks.ConstructEvent(raw, req.Headers["X-Oura-Signature"].ToString(), Environment.GetEnvironmentVariable("OURA_WEBHOOK_SECRET")!);
        if (ev.GetProperty("type").GetString() == "payment.succeeded")
        {
            // Mark the order data.reference as paid, once. Check data.amount.
        }
        return Results.Ok();
    }
    catch (OuraException)
    {
        return Results.BadRequest();
    }
});
```

Event types: `payment.succeeded`, `payment.failed`, `payment.expired`, `payment.cancelled`, and for refunds
`refund.succeeded`, `refund.failed` and `refund.manual_required` (eSewa and Fonepay: finish it in their portal).

## Check the return URL

When the customer comes back, OuraPayment adds signed parameters to your `return_url`. Check them before you
show "paid", and find the order by `payment_id` or `reference`, never by a parameter you added yourself.

```csharp
app.MapGet("/oura/return", (HttpRequest req) =>
{
    if (!Returns.Verify(req.QueryString.Value, Environment.GetEnvironmentVariable("OURA_WEBHOOK_SECRET")!))
    {
        return Results.BadRequest("Invalid return");
    }
    // req.Query["status"] is now trustworthy for display. The webhook still marks the order paid.
    return Results.Ok();
});
```

## Errors

Every failed call throws `OuraException` with `Code` (for example `VALIDATION_ERROR`, `UNAUTHORIZED`,
`CONFLICT`, `RATE_LIMITED`), `Status`, `Message`, `Details` and `RequestId`. Reads and calls with an
Idempotency-Key are retried twice on network errors, 429 and 5xx.

```csharp
new OuraClient(key, baseUrl: "https://api.ourapayment.com", httpClient: myHttpClient, maxRetries: 2);
```

## Development

```bash
dotnet test test/OuraPayment.Tests.csproj
```

## Links

* Docs: <https://docs.ourapayment.com/sdks/dotnet/>
* API reference: <https://docs.ourapayment.com/api/>
* Report a security issue: security@ourapayment.com

MIT licensed. Contributions are welcome.
