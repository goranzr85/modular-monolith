using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Modular.WebApi.IntegrationTests;

public sealed class ShippingTests : IClassFixture<ShopFactory>
{
    private const string OrderIdKey = "order.id";
    private const string Sku = "HEAD-01";

    private readonly ShopFactory _factory;

    public ShippingTests(ShopFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task AnOrder_GoesFromPlacedToShippedThroughAllModules_AndCanBeFollowedByItsId()
    {
        ConcurrentQueue<Activity> spans = new();
        using ActivityListener listener = new()
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = spans.Enqueue
        };
        ActivitySource.AddActivityListener(listener);
        HttpClient shopper = _factory.CreateShopper(Guid.NewGuid().ToString());
        HttpClient operatorClient = _factory.CreateShopClient("order:view", "order:ship", "order:cancel", "warehouse:view");
        CapturedLogs logs = new();
        _factory.Services.GetRequiredService<ILoggerFactory>().AddProvider(logs);
        Guid orderId = Guid.NewGuid();
        int onHand = (await StockAsync(operatorClient)).OnHand;

        ActivityTraceId placeTrace = await PlaceAsync(shopper, orderId);
        await EventuallyAsync(async () => (await shopper.GetAsync($"/api/my/payments/{orderId}")).IsSuccessStatusCode);
        await shopper.PostAsync($"/api/my/payments/{orderId}/client-secret", null);
        (HttpResponseMessage paid, ActivityTraceId payTrace) =
            await PostAsync(shopper, $"/api/my/payments/{orderId}/fake-result", new { succeeded = true });
        Assert.Equal(HttpStatusCode.NoContent, paid.StatusCode);
        await EventuallyAsync(async () => await StateAsync(shopper, orderId) == "Paid");
        (int OnHand, int Reserved) reserved = await StockAsync(operatorClient);

        (HttpResponseMessage shipped, ActivityTraceId shipTrace) = await PostAsync(operatorClient, $"/api/orders/{orderId}/ship", null);
        HttpResponseMessage canceled = await shopper.PostAsync($"/api/my/orders/{orderId}/cancel", null);
        await EventuallyAsync(async () => await StockAsync(operatorClient) == (onHand - 2, 0));

        Assert.Equal((onHand, 2), reserved);
        Assert.Equal(HttpStatusCode.NoContent, shipped.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, canceled.StatusCode);
        Assert.Equal("Shipped", await StateAsync(shopper, orderId));

        Activity[] own = spans.Where(span => Equals(span.GetTagItem(OrderIdKey), orderId.ToString())).ToArray();
        Activity reserve = Published(own, "ReserveStock");
        Activity stockReserved = Published(own, "StockReservedIntegrationEvent");
        AssertLinked(placeTrace, reserve);
        AssertLinked(reserve.TraceId, stockReserved);
        AssertLinked(stockReserved.TraceId, Published(own, "RequestPayment"));
        AssertLinked(payTrace, Published(own, "PaymentSucceededIntegrationEvent"));
        AssertLinked(shipTrace, Published(own, "OrderShippedIntegrationEvent"));
        Assert.All([placeTrace, payTrace, shipTrace], trace =>
            Assert.Contains(own, span => span.Kind == ActivityKind.Server && span.TraceId == trace));
        Assert.Contains(own, span => span.Kind == ActivityKind.Consumer && span.DisplayName == "ship-stock-handler process");
        Assert.Contains(own, span => span.Source.Name == "Npgsql" && span.TraceId == shipTrace);

        CapturedLog[] aboutTheOrder = logs.Entries
            .Where(entry => entry.Category.StartsWith("Modular.", StringComparison.Ordinal))
            .Where(entry => entry.Message.Contains(orderId.ToString(), StringComparison.Ordinal))
            .ToArray();
        Assert.NotEmpty(aboutTheOrder);
        Assert.DoesNotContain(aboutTheOrder, entry => entry.OrderId != orderId);
    }

    [Fact]
    public async Task Shipping_NeedsItsOwnPermission_AndAnOrderThatCanBeShipped()
    {
        string url = $"/api/orders/{Guid.NewGuid()}/ship";
        HttpClient shopper = _factory.CreateShopper(Guid.NewGuid().ToString());
        Guid unpaid = Guid.NewGuid();
        await PlaceAsync(shopper, unpaid);
        HttpClient operatorClient = _factory.CreateShopClient("order:ship");

        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateShopClient().PostAsync(url, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await shopper.PostAsync(url, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _factory.CreateShopClient("order:view", "order:cancel").PostAsync(url, null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await operatorClient.PostAsync(url, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await operatorClient.PostAsync($"/api/orders/{unpaid}/ship", null)).StatusCode);
        await shopper.PostAsync($"/api/my/orders/{unpaid}/cancel", null);
        await EventuallyAsync(async () => (await StockAsync(_factory.CreateShopClient("warehouse:view"))).Reserved == 0);
    }

    private static Activity Published(Activity[] spans, string message) => Assert.Single(spans, span =>
        span.Kind == ActivityKind.Producer && span.GetTagItem("messaging.message.type") is string type && type.EndsWith($".{message}", StringComparison.Ordinal));

    private static void AssertLinked(ActivityTraceId cause, Activity publish) =>
        Assert.Contains(publish.Links, link => link.Context.TraceId == cause);

    private static async Task<(HttpResponseMessage Response, ActivityTraceId Trace)> PostAsync(HttpClient client, string url, object? body)
    {
        ActivityTraceId trace = ActivityTraceId.CreateRandom();
        using HttpRequestMessage request = new(HttpMethod.Post, url) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Add("traceparent", $"00-{trace}-{ActivitySpanId.CreateRandom()}-01");

        return (await client.SendAsync(request), trace);
    }

    private async Task<ActivityTraceId> PlaceAsync(HttpClient shopper, Guid orderId)
    {
        decimal price = (await _factory.CreateShopClient().GetFromJsonAsync<JsonElement>($"/api/products/{Sku}")).GetProperty("price").GetDecimal();
        object order = new
        {
            orderId,
            items = new[] { new { sku = Sku, quantity = 2, price } },
            recipient = "Ana Doe",
            shippingAddress = new { street = "123 Main St", city = "Springfield", state = "IL", zip = "62704" }
        };
        ActivityTraceId trace = default;

        await EventuallyAsync(async () =>
        {
            (HttpResponseMessage response, trace) = await PostAsync(shopper, "/api/my/orders", order);

            return response.IsSuccessStatusCode;
        });

        return trace;
    }

    private static async Task<string?> StateAsync(HttpClient shopper, Guid orderId) =>
        (await shopper.GetFromJsonAsync<JsonElement>($"/api/my/orders/{orderId}")).GetProperty("state").GetString();

    private static async Task<(int OnHand, int Reserved)> StockAsync(HttpClient client)
    {
        JsonElement stock = await client.GetFromJsonAsync<JsonElement>($"/api/stock/{Sku}");

        return (stock.GetProperty("onHand").GetInt32(), stock.GetProperty("reserved").GetInt32());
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

    private sealed record CapturedLog(string Category, string Message, Guid? OrderId);

    private sealed class CapturedLogs : ILoggerProvider, ISupportExternalScope
    {
        private IExternalScopeProvider _scopes = new LoggerExternalScopeProvider();

        public ConcurrentQueue<CapturedLog> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

        public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

        public void Dispose()
        {
        }

        private Guid? CurrentOrder()
        {
            Guid?[] found = [null];
            _scopes.ForEachScope((scope, state) =>
            {
                if (scope is IReadOnlyDictionary<string, object> values && values.TryGetValue(OrderIdKey, out object? value))
                {
                    state[0] = (Guid)value;
                }
            }, found);

            return found[0];
        }

        private sealed class Logger(CapturedLogs logs, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                logs.Entries.Enqueue(new CapturedLog(category, formatter(state, exception), logs.CurrentOrder()));
        }
    }
}
