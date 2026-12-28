using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Modular.Common;
using Modular.Payments.Gateway;
using Xunit;

namespace Modular.Payments.IntegrationTests;

[Collection(nameof(PaymentsCollection))]
public sealed class GatewayResultLoggingTests
{
    private readonly PaymentsFixture _payments;

    public GatewayResultLoggingTests(PaymentsFixture payments)
    {
        _payments = payments;
    }

    [Fact]
    public async Task AResultForAnUnknownPayment_IsLoggedAsAWarning()
    {
        CapturingLogger logger = new();

        await RecordAsync(logger, new GatewayResult($"pi_{Guid.NewGuid():N}", GatewayOutcome.PaymentSucceeded));

        Assert.Equal([LogLevel.Warning], logger.Levels);
    }

    [Fact]
    public async Task AResultForAKnownPayment_CarriesTheOrderIdOnItsSpanAndLog()
    {
        (Guid orderId, _) = await _payments.StartedPaymentAsync();
        string gatewayPaymentId = (await _payments.FindAsync(orderId)).GatewayPaymentId!;
        CapturingLogger logger = new();
        using Activity activity = new Activity("webhook").Start();

        await RecordAsync(logger, new GatewayResult(gatewayPaymentId, GatewayOutcome.PaymentDeclined));

        Assert.Equal(orderId.ToString(), activity.GetTagItem(OrderTracing.OrderIdKey));
        Assert.Contains(logger.Scopes, scope => scope.TryGetValue(OrderTracing.OrderIdKey, out object? value) && Equals(value, orderId));
    }

    private Task RecordAsync(ILogger<GatewayResultRecorder> logger, GatewayResult result) => _payments.RunAsync<PaymentsDbContext>(dbContext =>
        new GatewayResultRecorder(dbContext, TimeProvider.System, logger).RecordAsync(result, CancellationToken.None));

    private sealed class CapturingLogger : ILogger<GatewayResultRecorder>
    {
        public List<LogLevel> Levels { get; } = [];
        public List<Dictionary<string, object>> Scopes { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            if (state is Dictionary<string, object> values)
            {
                Scopes.Add(values);
            }

            return null;
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Levels.Add(logLevel);
    }
}
