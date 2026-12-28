using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Modular.Common;
using Modular.Customers.IntegrationEvents;
using Modular.Notifications.Infrastructure.BackgroundJobs;
using Modular.Orders.IntegrationEvents;
using Xunit;

namespace Modular.Notifications.IntegrationTests;

[Collection(nameof(NotificationDatabaseCollection))]
public sealed class ProcessInboxMessagesJobTests
{
    private readonly NotificationDatabaseFixture _fixture;

    public ProcessInboxMessagesJobTests(NotificationDatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Execute_WithPendingOrderShippedMessage_SendsNotificationAndMarksProcessed()
    {
        // Regression test: OrderShippedNotificationHandler previously serialized the payload with
        // System.Text.Json while this job deserialized with Newtonsoft.Json + TypeNameHandling.All -
        // the payload never carried $type metadata, so deserialization produced a JObject instead of an
        // OrderShippedIntegrationEvent and every message was skipped as "invalid domain event type".
        await using NotificationTestApp app = await _fixture.CreateAppAsync();
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        NotificationDbContext dbContext = scope.ServiceProvider.GetRequiredService<NotificationDbContext>();

        Guid customerId = Guid.NewGuid();
        await app.Publisher.PublishAsync(new CustomerChanged(customerId, 1, new FullName("John", null, "Doe"),
            new Address("123 Main St", "Springfield", "IL", "62704"), $"{customerId:N}@example.com", null));
        Assert.NotNull(await Eventually.WaitForAsync(() => dbContext.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == customerId)));

        Guid orderId = Guid.NewGuid();
        OrderShippedIntegrationEvent shippedEvent = new()
        {
            OrderId = orderId,
            CustomerId = customerId,
            ShippedDate = DateOnly.FromDateTime(DateTime.UtcNow),
            Products = [("Widget", 2u, Price.Create(9.99m).Value)],
            TotalAmounts = Price.Create(19.98m).Value,
        };
        await app.Publisher.PublishAsync(shippedEvent);
        InboxMessage? received = await Eventually.WaitForAsync(() => dbContext.InboxMessages.AsNoTracking()
            .FirstOrDefaultAsync(m => m.MessageType == nameof(OrderShippedIntegrationEvent) && m.Payload.Contains(orderId.ToString())));
        Assert.NotNull(received);

        ProcessInboxMessagesJob job = ActivatorUtilities.CreateInstance<ProcessInboxMessagesJob>(scope.ServiceProvider);
        await job.Execute(null!);

        InboxMessage? inboxMessage = await dbContext.InboxMessages.AsNoTracking()
            .FirstOrDefaultAsync(m => m.MessageType == nameof(OrderShippedIntegrationEvent) && m.Payload.Contains(orderId.ToString()));

        Assert.NotNull(inboxMessage);
        Assert.NotNull(inboxMessage.ProcessedAt);
    }

    [Fact]
    public async Task Execute_WithNoPendingMessages_CompletesWithoutError()
    {
        await using NotificationTestApp app = await _fixture.CreateAppAsync();
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();

        ProcessInboxMessagesJob job = ActivatorUtilities.CreateInstance<ProcessInboxMessagesJob>(scope.ServiceProvider);

        Exception? exception = await Record.ExceptionAsync(() => job.Execute(null!));

        Assert.Null(exception);
    }
}
