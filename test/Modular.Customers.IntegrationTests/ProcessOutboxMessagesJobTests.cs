using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Modular.Common;
using Modular.Customers.Infrastructure.BackgroundJobs;
using Modular.Customers.IntegrationEvents;
using Modular.Customers.Models;
using Modular.Customers.UseCases.Profile.Save;
using Xunit;

namespace Modular.Customers.IntegrationTests;

[Collection(nameof(OutboxJobDatabaseCollection))]
public sealed class ProcessOutboxMessagesJobTests
{
    private readonly CustomerDatabaseFixture _fixture;

    public ProcessOutboxMessagesJobTests(CustomerDatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    [Theory]
    [InlineData("CustomerCreatedEvent", 1)]
    [InlineData("CustomerChangedEvent", 2)]
    public async Task Execute_WithAPendingEvent_PublishesTheFullStateAndMarksTheRowProcessed(string eventType, long version)
    {
        await using AsyncServiceScope scope = _fixture.Services.CreateAsyncScope();
        SaveProfileCommandHandler handler = scope.ServiceProvider.GetRequiredService<SaveProfileCommandHandler>();
        CustomerDbContext dbContext = scope.ServiceProvider.GetRequiredService<CustomerDbContext>();
        Guid customerId = Guid.NewGuid();
        string email = $"{customerId:N}@example.com";

        await using PublishedMessageListener<CustomerChanged> listener =
            await PublishedMessageListener<CustomerChanged>.StartAsync(_fixture.Connection);

        for (int i = 1; i <= version; i++)
        {
            ErrorOr<Unit> result = await handler.Handle(new SaveProfileCommand(customerId, email, "John", null, "Doe", "555",
                new AddressDto($"{i} Main St", "Springfield", "62704", "IL")), CancellationToken.None);
            Assert.False(result.IsError);
        }

        await ActivatorUtilities.CreateInstance<ProcessOutboxMessagesJob>(scope.ServiceProvider).Execute(null!);

        OutboxMessage row = await dbContext.OutboxMessages.AsNoTracking()
            .SingleAsync(m => m.Type == eventType && m.Content.Contains(customerId.ToString()));
        Assert.NotNull(row.ProcessedOnUtc);
        Assert.Null(row.Error);

        Assert.True(await listener.AnyAsync(e => e.CustomerId == customerId && e.Version == version
            && e.ShippingAddress.Street == $"{version} Main St" && e.Email == email && e.PhoneNumber == "555"));
    }
}
