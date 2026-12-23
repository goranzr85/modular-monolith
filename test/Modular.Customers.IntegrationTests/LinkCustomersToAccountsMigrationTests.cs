using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Testcontainers.PostgreSql;
using Xunit;

namespace Modular.Customers.IntegrationTests;

public sealed class LinkCustomersToAccountsMigrationTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgresContainer = new PostgreSqlBuilder("postgres:16-alpine").Build();

    public Task InitializeAsync() => _postgresContainer.StartAsync();

    public Task DisposeAsync() => _postgresContainer.DisposeAsync().AsTask();

    [Fact]
    public async Task Up_DeletesCustomersWithoutAnAccountAndTheirUnpublishedMessages()
    {
        await using CustomerDbContext dbContext = new(new DbContextOptionsBuilder<CustomerDbContext>()
            .UseNpgsql(_postgresContainer.GetConnectionString()).Options);
        IMigrator migrator = dbContext.GetService<IMigrator>();

        await migrator.MigrateAsync("AddCustomerVersion");
        await dbContext.Database.ExecuteSqlRawAsync("""
            INSERT INTO "Users"."Customers" ("Id", "FirstName", "LastName", "Street", "City", "State", "Zip",
                "ShippingStreet", "ShippingCity", "ShippingState", "ShippingZip", "Phone", "PrimaryContactType", "Version")
            VALUES (gen_random_uuid(), 'Old', 'Customer', 's', 'c', 's', 'z', 's', 'c', 's', 'z', '555', 'Phone', 1);
            INSERT INTO "Users"."OutboxMessages" ("Id", "Type", "Content", "OccurredOnUtc")
            VALUES (gen_random_uuid(), 'CustomerChangedNameEvent', 'old', now());
            """);

        await migrator.MigrateAsync();

        Assert.Equal(0, await dbContext.Customers.CountAsync());
        Assert.Equal(0, await dbContext.OutboxMessages.CountAsync());
    }
}
