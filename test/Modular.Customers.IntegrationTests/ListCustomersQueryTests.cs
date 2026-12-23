using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Modular.Common;
using Modular.Customers.Models;
using Modular.Customers.UseCases.Get;
using Modular.Customers.UseCases.List;
using Modular.Customers.UseCases.Profile.Save;
using Xunit;

namespace Modular.Customers.IntegrationTests;

[Collection(nameof(CustomerDatabaseCollection))]
public sealed class ListCustomersQueryTests : IAsyncLifetime
{
    private readonly CustomerDatabaseFixture _fixture;
    private readonly string _tag = Guid.NewGuid().ToString("N")[..8];
    private readonly Guid _ana = Guid.NewGuid();
    private readonly Guid _bob = Guid.NewGuid();

    public ListCustomersQueryTests(CustomerDatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await SaveAsync(_bob, "Bob", null, $"B{_tag}", $"bob_{_tag}@example.com");
        await SaveAsync(_ana, "Ana", "Maria", $"A{_tag}", $"ana.{_tag}@example.com");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Handle_FindsPartsOfTheNameAndEmail_IgnoringCase()
    {
        Assert.Equal([_ana, _bob], await FindAsync(_tag.ToUpperInvariant()));
        Assert.Equal([_ana], await FindAsync($"ana a{_tag}"));
        Assert.Equal([_ana], await FindAsync($"ANA MARIA A{_tag}"));
        Assert.Equal([_bob], await FindAsync($"bob_{_tag}"));
    }

    [Fact]
    public async Task Handle_TreatsWildcardsAsOrdinaryCharacters()
    {
        Assert.Empty(await FindAsync($"ana_{_tag}"));
        Assert.Empty(await FindAsync($"%{_tag}"));
    }

    [Fact]
    public async Task Handle_ReturnsPages()
    {
        ErrorOr<PagedResult<CustomerListItem>> second = await ListAsync(new ListCustomersQuery(2, 1, _tag));
        ErrorOr<PagedResult<CustomerListItem>> tooLarge = await ListAsync(new ListCustomersQuery(1, 101, null));

        Assert.Equal(_bob, Assert.Single(second.Value.Items).Id);
        Assert.Equal(2, second.Value.TotalCount);
        Assert.Equal(ErrorType.Validation, tooLarge.FirstError.Type);
    }

    [Fact]
    public async Task GetCustomer_ReturnsTheDetails_OrNotFound()
    {
        await using AsyncServiceScope scope = _fixture.Services.CreateAsyncScope();
        GetCustomerQueryHandler handler = scope.ServiceProvider.GetRequiredService<GetCustomerQueryHandler>();

        ErrorOr<CustomerDetails> found = await handler.Handle(new GetCustomerQuery(_ana), CancellationToken.None);
        ErrorOr<CustomerDetails> unknown = await handler.Handle(new GetCustomerQuery(Guid.NewGuid()), CancellationToken.None);

        Assert.Equal("Springfield", found.Value.ShippingAddress.City);
        Assert.Equal(ErrorType.NotFound, unknown.FirstError.Type);
    }

    private async Task<List<Guid>> FindAsync(string search) =>
        (await ListAsync(new ListCustomersQuery(null, null, search))).Value.Items.Select(c => c.Id).ToList();

    private async Task<ErrorOr<PagedResult<CustomerListItem>>> ListAsync(ListCustomersQuery query)
    {
        await using AsyncServiceScope scope = _fixture.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<ListCustomersQueryHandler>().Handle(query, CancellationToken.None);
    }

    private async Task SaveAsync(Guid id, string firstName, string? middleName, string lastName, string email)
    {
        await using AsyncServiceScope scope = _fixture.Services.CreateAsyncScope();

        ErrorOr<Unit> result = await scope.ServiceProvider.GetRequiredService<SaveProfileCommandHandler>()
            .Handle(new SaveProfileCommand(id, email, firstName, middleName, lastName, null,
                new AddressDto("123 Main St", "Springfield", "62704", "IL")), CancellationToken.None);

        Assert.False(result.IsError);
    }
}
