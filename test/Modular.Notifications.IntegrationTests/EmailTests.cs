using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Modular.Common;
using Modular.Common.Events;
using Modular.Customers.IntegrationEvents;
using Modular.Notifications.Infrastructure.BackgroundJobs;
using Modular.Orders.IntegrationEvents;
using Modular.Payments.IntegrationEvents;
using Xunit;

namespace Modular.Notifications.IntegrationTests;

[Collection(nameof(NotificationDatabaseCollection))]
public sealed class EmailTests
{
    private const int ClosedPort = 1;

    private static readonly OrderedItem Lamp = new("LAMP-01", "Desk lamp", 1249.5m, 2);
    private static readonly OrderedItem Mouse = new("MOUS-01", "Mouse", 20m, 1);
    private static readonly ShippedTo Home = new("8 Parcel Way", "Springfield", "IL", "62704");

    private readonly NotificationDatabaseFixture _fixture;
    private readonly TestClock _clock = new();
    private readonly CapturedLogs _logs = new();
    private readonly Guid _orderId = Guid.NewGuid();
    private readonly Guid _customerId = Guid.NewGuid();

    public EmailTests(NotificationDatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    private string Address => $"{_customerId:N}@example.com";

    private string Number => _orderId.ToString()[..8];

    [Fact]
    public async Task APaidOrder_IsConfirmedOnce_WithItemsTotalAndAddress()
    {
        ReceivedEmail email = await SendTwiceAsync(new OrderPaidIntegrationEvent(_orderId, _customerId, [Lamp, Mouse], 2519m, "Ana Doe", Home));

        Assert.Equal(("shop@eshop.test", $"Order {Number} is confirmed"), (email.From, email.Subject));
        AssertContains(email, "Hello Ana,", "2 x Desk lamp, $1,249.50 each", "1 x Mouse, $20.00 each", "Total: $2,519.00",
            "Ana Doe\n8 Parcel Way\nSpringfield, IL 62704", "You can cancel the order until it ships.");
    }

    [Fact]
    public async Task AShippedOrder_IsAnnouncedOnce_WithItemsAndAddress()
    {
        ReceivedEmail email = await SendTwiceAsync(Shipped());

        Assert.Equal($"Order {Number} has shipped", email.Subject);
        AssertContains(email, "2 x Desk lamp", "Ana Doe\n8 Parcel Way\nSpringfield, IL 62704");
    }

    [Fact]
    public async Task AnOrderWithoutStock_IsCanceledOnce_WithTheMissingProducts()
    {
        ReceivedEmail email = await SendTwiceAsync(new OrderCanceledIntegrationEvent(_orderId, _customerId,
            CancellationReason.OutOfStock, [Lamp.Sku], false, [Lamp, Mouse], 2519m));

        Assert.Equal($"Order {Number} was canceled", email.Subject);
        AssertContains(email, "we do not have enough of these products:\nDesk lamp\n", "You were not charged.");
        Assert.DoesNotContain("Mouse", email.Text);
        Assert.DoesNotContain("refund", email.Text);
    }

    [Theory]
    [InlineData(CancellationReason.CanceledByOperator, true, "canceled by the shop", "We are refunding the full amount, $2,519.00")]
    [InlineData(CancellationReason.CanceledByCustomer, true, "as you asked", "We are refunding the full amount, $2,519.00")]
    [InlineData(CancellationReason.PaymentExpired, false, "not paid in time", "We have not recorded a payment")]
    public async Task ACanceledOrder_SaysWhy_AndWhetherARefundFollows(CancellationReason reason, bool wasPaid, string why, string refund)
    {
        ReceivedEmail email = await SendTwiceAsync(new OrderCanceledIntegrationEvent(_orderId, _customerId, reason, [], wasPaid,
            [Lamp, Mouse], 2519m));

        AssertContains(email, why, refund);
    }

    [Fact]
    public async Task ARefund_IsAnnouncedOnce_WithTheAmount()
    {
        ReceivedEmail email = await SendTwiceAsync(new PaymentRefundedIntegrationEvent(_orderId, _customerId, 2519m));

        Assert.Equal($"Your money for order {Number} was returned", email.Subject);
        AssertContains(email, "We returned $2,519.00");
    }

    [Fact]
    public async Task AnEmailForAnUnknownCustomer_IsSentAfterTheCustomerArrives()
    {
        await using NotificationTestApp app = await _fixture.CreateAppAsync(_clock);
        Guid messageId = await PublishAsync(app, Shipped());

        await ProcessInboxAsync(app);
        InboxMessage waiting = await FindAsync(app, messageId);
        await PublishCustomerAsync(app);
        _clock.Advance(TimeSpan.FromSeconds(3));
        await ProcessInboxAsync(app);

        Assert.Equal((null, 1), (waiting.ProcessedAt, waiting.FailedAttempts));
        Assert.Single(await _fixture.Mailpit.SentToAsync(Address));
        InboxMessage sent = await FindAsync(app, messageId);
        Assert.NotNull(sent.ProcessedAt);
        Assert.Null(sent.Error);
    }

    [Fact]
    public async Task WithSmtpDown_TheEmailWaitsWithAPause_AndIsSentLater()
    {
        Guid messageId;
        InboxMessage waiting;

        await using (NotificationTestApp app = await _fixture.CreateAppAsync(_clock, ClosedPort))
        {
            await PublishCustomerAsync(app);
            messageId = await PublishAsync(app, Shipped());
            await ProcessInboxAsync(app);
            await ProcessInboxAsync(app);
            waiting = await FindAsync(app, messageId);
        }

        await using NotificationTestApp recovered = await _fixture.CreateAppAsync(_clock);
        _clock.Advance(TimeSpan.FromSeconds(3));
        await ProcessInboxAsync(recovered);

        Assert.Equal((null, 1), (waiting.ProcessedAt, waiting.FailedAttempts));
        Assert.Single(await _fixture.Mailpit.SentToAsync(Address));
        Assert.NotNull((await FindAsync(recovered, messageId)).ProcessedAt);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnEmailNotSentIn24Hours_IsMarkedAsFailedAndLogged(bool isCustomerKnown)
    {
        await using NotificationTestApp app = await _fixture.CreateAppAsync(_clock, ClosedPort);
        Guid messageId = await PublishAsync(app, Shipped());

        if (isCustomerKnown)
        {
            await PublishCustomerAsync(app);
        }

        _clock.Advance(TimeSpan.FromHours(23));
        await ProcessInboxAsync(app);
        InboxMessage waiting = await FindAsync(app, messageId);
        int errorsWhileWaiting = ErrorsAbout(messageId);
        _clock.Advance(TimeSpan.FromHours(1));
        await ProcessInboxAsync(app);
        InboxMessage failed = await FindAsync(app, messageId);

        Assert.Equal((null, null, 0), (waiting.ProcessedAt, waiting.Error, errorsWhileWaiting));
        Assert.NotNull(failed.ProcessedAt);
        Assert.False(string.IsNullOrEmpty(failed.Error));
        Assert.Equal(1, ErrorsAbout(messageId));
        Assert.Empty(await _fixture.Mailpit.SentToAsync(Address));
    }

    [Fact]
    public async Task AnEmailTheServerRejects_IsNotTakenForSent()
    {
        await using NotificationTestApp app = await _fixture.CreateAppAsync(_clock);
        await PublishCustomerAsync(app, $"{_customerId:N}@rejected.test");
        Guid messageId = await PublishAsync(app, Shipped());

        await ProcessInboxAsync(app);

        InboxMessage waiting = await FindAsync(app, messageId);
        Assert.Equal((null, 1), (waiting.ProcessedAt, waiting.FailedAttempts));
    }

    [Fact]
    public async Task AnUnreadableMessage_FailsAtOnce_AndDoesNotStopTheNextOne()
    {
        await using NotificationTestApp app = await _fixture.CreateAppAsync(_clock);
        Guid unreadableId = Guid.NewGuid();

        await using (AsyncServiceScope scope = app.Services.CreateAsyncScope())
        {
            NotificationDbContext dbContext = scope.ServiceProvider.GetRequiredService<NotificationDbContext>();
            dbContext.InboxMessages.Add(new InboxMessage
            {
                Id = unreadableId,
                MessageType = "Unknown",
                Payload = "{}",
                ReceivedAt = _clock.GetUtcNow()
            });
            await dbContext.SaveChangesAsync();
        }

        await PublishCustomerAsync(app);
        await PublishAsync(app, Shipped());
        await ProcessInboxAsync(app);

        InboxMessage unreadable = await FindAsync(app, unreadableId);
        Assert.NotNull(unreadable.ProcessedAt);
        Assert.NotNull(unreadable.Error);
        Assert.Equal(1, ErrorsAbout(unreadableId));
        Assert.Single(await _fixture.Mailpit.SentToAsync(Address));
    }

    private OrderShippedIntegrationEvent Shipped() => new()
    {
        OrderId = _orderId,
        CustomerId = _customerId,
        ShippedDate = DateOnly.FromDateTime(DateTime.UtcNow),
        Products = [(Lamp.Name, Lamp.Quantity, Price.Create(Lamp.Price).Value)],
        TotalAmounts = Price.Create(2499m).Value,
        Recipient = "Ana Doe",
        ShippingAddress = Home
    };

    private async Task<ReceivedEmail> SendTwiceAsync(IIntegrationEvent message)
    {
        await using NotificationTestApp app = await _fixture.CreateAppAsync(_clock);
        await PublishCustomerAsync(app);
        Guid messageId = await PublishAsync(app, message);
        await ProcessInboxAsync(app);

        await app.Publisher.PublishAsync(message, messageId);
        await Task.Delay(TimeSpan.FromSeconds(1));
        await ProcessInboxAsync(app);

        ReceivedEmail email = Assert.Single(await _fixture.Mailpit.SentToAsync(Address));
        AssertContains(email, $"http://localhost:4200/orders/{_orderId}");

        return email;
    }

    private static void AssertContains(ReceivedEmail email, params string[] expected) =>
        Assert.All(expected, text => Assert.Contains(text, email.Text));

    private async Task PublishCustomerAsync(NotificationTestApp app, string? address = null)
    {
        await app.Publisher.PublishAsync(new CustomerChanged(_customerId, 1, new FullName("Ana", null, "Doe"),
            new Address("123 Main St", "Springfield", "IL", "62704"), address ?? Address, null));

        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        NotificationDbContext dbContext = scope.ServiceProvider.GetRequiredService<NotificationDbContext>();
        Assert.NotNull(await Eventually.WaitForAsync(() =>
            dbContext.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == _customerId)));
    }

    private static async Task<Guid> PublishAsync(NotificationTestApp app, IIntegrationEvent message)
    {
        Guid messageId = Guid.NewGuid();
        await app.Publisher.PublishAsync(message, messageId);

        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        NotificationDbContext dbContext = scope.ServiceProvider.GetRequiredService<NotificationDbContext>();
        Assert.NotNull(await Eventually.WaitForAsync(() =>
            dbContext.InboxMessages.AsNoTracking().FirstOrDefaultAsync(m => m.Id == messageId)));

        return messageId;
    }

    private async Task ProcessInboxAsync(NotificationTestApp app)
    {
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        await ActivatorUtilities.CreateInstance<ProcessInboxMessagesJob>(scope.ServiceProvider, _logs).Execute(null!);
    }

    private static async Task<InboxMessage> FindAsync(NotificationTestApp app, Guid messageId)
    {
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<NotificationDbContext>().InboxMessages.AsNoTracking()
            .SingleAsync(m => m.Id == messageId);
    }

    private int ErrorsAbout(Guid messageId) => _logs.Errors.Count(error => error.Contains(messageId.ToString()));

    private sealed class TestClock : TimeProvider
    {
        private TimeSpan _offset;

        public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + _offset;

        public void Advance(TimeSpan time) => _offset += time;
    }

    private sealed class CapturedLogs : ILogger<ProcessInboxMessagesJob>
    {
        public ConcurrentQueue<string> Errors { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error)
            {
                Errors.Enqueue(formatter(state, exception));
            }
        }
    }
}
