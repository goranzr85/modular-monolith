using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Stripe;
using Xunit;

namespace Modular.WebApi.IntegrationTests;

public sealed class StripeWebhookTests : IClassFixture<ShopFactory>, IDisposable
{
    private const string WebhookSecret = "whsec_test";
    private const string CurrentVersion = "2026-12-16.endive";
    private const string ShopperPermissions = "customer:own order:place order:own payment:own";

    private static readonly object ShippingAddress = new { street = "123 Main St", city = "Springfield", state = "IL", zip = "62704" };

    private readonly WebApplicationFactory<Program> _shop;

    public StripeWebhookTests(ShopFactory factory)
    {
        _shop = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Payments:Gateway", "Stripe");
            builder.UseSetting("Stripe:SecretKey", "sk_test_none");
            builder.UseSetting("Stripe:PublishableKey", "pk_test_none");
            builder.UseSetting("Stripe:WebhookSecret", WebhookSecret);
            builder.ConfigureTestServices(services => services.AddSingleton<IStripeClient>(new StripeClient("sk_test_none",
                httpClient: new SystemNetHttpClient(new HttpClient(new StubStripe()), maxNetworkRetries: 0))));
        });
    }

    public void Dispose() => _shop.Dispose();

    [Fact]
    public async Task SignedWebhooks_PayAnOrder_AndCompleteAndFailItsRefund()
    {
        HttpClient shopper = Client(ShopperPermissions);
        Guid orderId = await PayableOrderAsync(shopper);
        JsonElement offered = await PaymentAsync(shopper, orderId);
        HttpResponseMessage started = await shopper.PostAsync($"/api/my/payments/{orderId}/client-secret", null);
        string paymentIntent = $"pi_{orderId:N}";
        string succeeded = PaymentEvent("payment_intent.succeeded", paymentIntent);

        HttpStatusCode declined = await SendAsync(PaymentEvent("payment_intent.payment_failed", paymentIntent));
        string? afterDecline = Text(await PaymentAsync(shopper, orderId), "status");
        HttpStatusCode paid = await SendAsync(succeeded);
        JsonElement afterPayment = await PaymentAsync(shopper, orderId);
        HttpStatusCode paidAgain = await SendAsync(succeeded);
        JsonElement afterRepeat = await PaymentAsync(shopper, orderId);
        await EventuallyAsync(async () => await OrderStateAsync(shopper, orderId) == "Paid");

        Assert.Equal("pk_test_none", Text(offered, "stripePublishableKey"));
        Assert.Equal($"{paymentIntent}_secret", Text(await started.Content.ReadFromJsonAsync<JsonElement>(), "clientSecret"));
        Assert.Equal((HttpStatusCode.OK, "AwaitingPayment"), (declined, afterDecline));
        Assert.Equal((HttpStatusCode.OK, "Paid"), (paid, Text(afterPayment, "status")));
        Assert.Equal(HttpStatusCode.OK, paidAgain);
        Assert.Equal(afterPayment.GetRawText(), afterRepeat.GetRawText());

        await Client("order:cancel").PostAsync($"/api/orders/{orderId}/cancel", null);
        await EventuallyAsync(async () => Text(await PaymentAsync(shopper, orderId), "refundStatus") == "Pending");
        await SendAsync(RefundEvent("refund.created", paymentIntent, "pending"));
        string? whilePending = Text(await PaymentAsync(shopper, orderId), "refundStatus");
        await SendAsync(RefundEvent("refund.updated", paymentIntent, "succeeded"));
        string? afterRefund = Text(await PaymentAsync(shopper, orderId), "refundStatus");
        await SendAsync(RefundEvent("refund.failed", paymentIntent, "failed"));
        await SendAsync(RefundEvent("refund.updated", paymentIntent, "succeeded"));

        Assert.Equal(("Pending", "Completed"), (whilePending, afterRefund));
        Assert.Equal("Failed", Text(await PaymentAsync(shopper, orderId), "refundStatus"));
    }

    [Fact]
    public async Task ABadSignature_Gives400()
    {
        string payload = PaymentEvent("payment_intent.succeeded", "pi_unknown");

        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(payload, EventUtility.GenerateSignatureHeader(payload, "whsec_other")));
        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(payload, EventUtility.GenerateSignatureHeader("{}", WebhookSecret)));
        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(payload, "nonsense"));
        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(payload, null));
    }

    [Fact]
    public async Task AnUnknownPaymentOrEvent_Gives200_AlsoFromAnotherApiVersion()
    {
        Assert.Equal(HttpStatusCode.OK, await SendAsync(PaymentEvent("payment_intent.succeeded", "pi_unknown")));
        Assert.Equal(HttpStatusCode.OK, await SendAsync(PaymentEvent("payment_intent.created", "pi_unknown")));
        Assert.Equal(HttpStatusCode.OK, await SendAsync(PaymentEvent("payment_intent.succeeded", "pi_unknown", "2025-03-31.basil")));
    }

    [Fact]
    public async Task TheFakeResult_DoesNotExistWithStripe()
    {
        HttpResponseMessage answer = await Client(ShopperPermissions)
            .PostAsJsonAsync($"/api/my/payments/{Guid.NewGuid()}/fake-result", new { succeeded = true });

        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
    }

    private Task<HttpStatusCode> SendAsync(string payload) =>
        SendAsync(payload, EventUtility.GenerateSignatureHeader(payload, WebhookSecret));

    private async Task<HttpStatusCode> SendAsync(string payload, string? signature)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, "/api/payments/webhook")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };

        if (signature is not null)
        {
            request.Headers.TryAddWithoutValidation("Stripe-Signature", signature);
        }

        return (await Client(null).SendAsync(request)).StatusCode;
    }

    private HttpClient Client(string? permissions)
    {
        HttpClient client = _shop.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        if (permissions is not null)
        {
            client.DefaultRequestHeaders.Add("X-Test-Permissions", permissions);
            client.DefaultRequestHeaders.Add("X-Test-Subject", Guid.NewGuid().ToString());
            client.DefaultRequestHeaders.Add("X-Test-Email", "shopper@example.test");
        }

        return client;
    }

    private static string PaymentEvent(string type, string paymentIntent, string apiVersion = CurrentVersion) =>
        EventJson(type, apiVersion, new { id = paymentIntent, @object = "payment_intent" });

    private static string RefundEvent(string type, string paymentIntent, string status) =>
        EventJson(type, CurrentVersion, new { id = "re_1", @object = "refund", status, payment_intent = paymentIntent });

    private static string EventJson(string type, string apiVersion, object data) => JsonSerializer.Serialize(new
    {
        id = "evt_1",
        @object = "event",
        api_version = apiVersion,
        type,
        data = new { @object = data }
    });

    private static Task<JsonElement> PaymentAsync(HttpClient shopper, Guid orderId) =>
        shopper.GetFromJsonAsync<JsonElement>($"/api/my/payments/{orderId}");

    private static async Task<string?> OrderStateAsync(HttpClient shopper, Guid orderId) =>
        Text(await shopper.GetFromJsonAsync<JsonElement>($"/api/my/orders/{orderId}"), "state");

    private static string? Text(JsonElement json, string property) => json.GetProperty(property).GetString();

    private async Task<Guid> PayableOrderAsync(HttpClient shopper)
    {
        Guid orderId = Guid.NewGuid();
        decimal price = (await Client(null).GetFromJsonAsync<JsonElement>("/api/products/DOCK-01")).GetProperty("price").GetDecimal();
        object order = new
        {
            orderId,
            items = new[] { new { sku = "DOCK-01", quantity = 1, price } },
            recipient = "Ana Doe",
            shippingAddress = ShippingAddress
        };

        await EventuallyAsync(async () => (await shopper.PostAsJsonAsync("/api/my/orders", order)).IsSuccessStatusCode);
        await EventuallyAsync(async () => (await shopper.GetAsync($"/api/my/payments/{orderId}")).IsSuccessStatusCode);

        return orderId;
    }

    private static async Task EventuallyAsync(Func<Task<bool>> condition)
    {
        for (int attempt = 0; attempt < 120; attempt++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(250);
        }

        Assert.Fail("The condition was not met in 30 seconds.");
    }

    private sealed class StubStripe : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string key = request.Headers.TryGetValues("Idempotency-Key", out IEnumerable<string>? keys) ? keys.Single() : "";
            string id = $"pi_{key.Replace("-", "")}";
            object answer = request.RequestUri!.AbsolutePath == "/v1/refunds"
                ? new { id = "re_1", @object = "refund", status = "pending" }
                : new { id, @object = "payment_intent", client_secret = $"{id}_secret" };

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(answer) });
        }
    }
}
