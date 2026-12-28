using System.Net;
using System.Text;
using Modular.Payments.Gateway;
using Stripe;
using Xunit;

namespace Modular.Payments.IntegrationTests;

public sealed class StripePaymentGatewayTests
{
    private static readonly Guid OrderId = Guid.Parse("0f8b2a54-6c1d-4a7e-9a43-1f2e3d4c5b6a");

    private readonly StubStripe _stripe = new();
    private readonly StripePaymentGateway _gateway;

    public StripePaymentGatewayTests()
    {
        _gateway = new StripePaymentGateway(new StripeClient("sk_test_none",
            httpClient: new SystemNetHttpClient(new HttpClient(_stripe), maxNetworkRetries: 0)));
    }

    [Fact]
    public async Task APayment_IsCreatedInCents_ForCardsOnly_WithTheOrderIdAsIdempotencyKey()
    {
        _stripe.Answer(HttpStatusCode.OK, """{"id":"pi_1","object":"payment_intent","client_secret":"pi_1_secret"}""");

        GatewayPayment payment = await _gateway.CreatePaymentAsync(OrderId, 19.99m, CancellationToken.None);

        Assert.Equal(new GatewayPayment("pi_1", "pi_1_secret"), payment);
        (string request, string body, string? idempotencyKey) = Assert.Single(_stripe.Requests);
        Assert.Equal("POST /v1/payment_intents", request);
        Assert.Equal(OrderId.ToString(), idempotencyKey);
        Assert.Contains("amount=1999", body);
        Assert.Contains("currency=usd", body);
        Assert.Contains("allowed_payment_method_types[0]=card", body);
        Assert.Contains($"metadata[order_id]={OrderId}", body);
    }

    [Fact]
    public async Task AnUnpaidPayment_IsCanceled()
    {
        _stripe.Answer(HttpStatusCode.OK, """{"id":"pi_1","object":"payment_intent","status":"canceled"}""");

        Assert.Equal(CancellationAnswer.Canceled, await _gateway.CancelPaymentAsync("pi_1", CancellationToken.None));
        Assert.Equal("POST /v1/payment_intents/pi_1/cancel", Assert.Single(_stripe.Requests).Request);
    }

    [Theory]
    [InlineData("succeeded", true)]
    [InlineData("canceled", false)]
    public async Task ARefusedCancellation_IsAnsweredFromTheCurrentState(string status, bool isPaid)
    {
        _stripe.Answer(HttpStatusCode.BadRequest, Error("payment_intent_unexpected_state"));
        _stripe.Answer(HttpStatusCode.OK, $$"""{"id":"pi_1","object":"payment_intent","status":"{{status}}"}""");

        CancellationAnswer answer = await _gateway.CancelPaymentAsync("pi_1", CancellationToken.None);

        Assert.Equal(isPaid ? CancellationAnswer.AlreadyPaid : CancellationAnswer.Canceled, answer);
    }

    [Fact]
    public async Task ACancellationWhileThePaymentIsProcessed_FailsAndIsTriedAgainLater()
    {
        _stripe.Answer(HttpStatusCode.BadRequest, Error("payment_intent_unexpected_state"));
        _stripe.Answer(HttpStatusCode.OK, """{"id":"pi_1","object":"payment_intent","status":"processing"}""");

        await Assert.ThrowsAsync<StripeException>(() => _gateway.CancelPaymentAsync("pi_1", CancellationToken.None));
    }

    [Fact]
    public async Task ARefund_ReturnsTheFullAmount()
    {
        _stripe.Answer(HttpStatusCode.OK, """{"id":"re_1","object":"refund","status":"pending"}""");

        Assert.Equal("re_1", await _gateway.RefundAsync(OrderId, "pi_1", CancellationToken.None));
        (string request, string body, _) = Assert.Single(_stripe.Requests);
        Assert.Equal("POST /v1/refunds", request);
        Assert.Contains("payment_intent=pi_1", body);
        Assert.DoesNotContain("amount", body);
    }

    [Fact]
    public async Task ARefundThatStripeAlreadyMade_IsFoundInsteadOfRepeated()
    {
        _stripe.Answer(HttpStatusCode.BadRequest, Error("charge_already_refunded"));
        _stripe.Answer(HttpStatusCode.OK, """{"object":"list","data":[{"id":"re_1","object":"refund","status":"succeeded"}]}""");

        Assert.Equal("re_1", await _gateway.RefundAsync(OrderId, "pi_1", CancellationToken.None));
        Assert.Equal("GET /v1/refunds", _stripe.Requests[1].Request);
    }

    [Fact]
    public async Task AnyOtherRefusal_IsNotSwallowed()
    {
        _stripe.Answer(HttpStatusCode.BadRequest, Error("balance_insufficient"));

        await Assert.ThrowsAsync<StripeException>(() => _gateway.RefundAsync(OrderId, "pi_1", CancellationToken.None));
    }

    private static string Error(string code) =>
        "{\"error\":{\"type\":\"invalid_request_error\",\"code\":\"" + code + "\",\"message\":\"Refused.\"}}";

    private sealed class StubStripe : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> _answers = new();

        public List<(string Request, string Body, string? IdempotencyKey)> Requests { get; } = [];

        public void Answer(HttpStatusCode status, string json) =>
            _answers.Enqueue(new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") });

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string body = request.Content is null ? "" : WebUtility.UrlDecode(await request.Content.ReadAsStringAsync(cancellationToken));
            string? key = request.Headers.TryGetValues("Idempotency-Key", out IEnumerable<string>? keys) ? keys.Single() : null;
            Requests.Add(($"{request.Method} {request.RequestUri!.AbsolutePath}", body, key));

            return _answers.Dequeue();
        }
    }
}
