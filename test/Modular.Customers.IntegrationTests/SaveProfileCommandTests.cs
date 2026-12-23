using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Modular.Common;
using Modular.Customers.Models;
using Modular.Customers.UseCases.Profile.Get;
using Modular.Customers.UseCases.Profile.Save;
using Xunit;

namespace Modular.Customers.IntegrationTests;

[Collection(nameof(CustomerDatabaseCollection))]
public sealed class SaveProfileCommandTests
{
    private readonly CustomerDatabaseFixture _fixture;

    public SaveProfileCommandTests(CustomerDatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    private static SaveProfileCommand Valid(Guid customerId) => new(customerId, $"{customerId:N}@example.com", "John", "Q", "Doe",
        "+15551234567", new AddressDto("123 Main St", "Springfield", "62704", "IL"));

    [Fact]
    public async Task Handle_ForANewAccount_CreatesTheCustomerWithTheIdOfTheAccount()
    {
        Guid id = Guid.NewGuid();

        ErrorOr<Unit> result = await SaveAsync(Valid(id));

        Assert.False(result.IsError);
        Customer customer = await LoadAsync(id);
        Assert.Equal(("John", "Q", "Doe"), (customer.FullName.FirstName, customer.FullName.MiddleName, customer.FullName.LastName));
        Assert.Equal("Springfield", customer.ShippingAddress.City);
        Assert.Equal($"{id:N}@example.com", customer.Email);
        Assert.Equal("+15551234567", customer.Phone);
        Assert.Equal(["CustomerCreatedEvent"], await EventsAsync(id));
    }

    [Fact]
    public async Task Handle_ForAnExistingCustomer_ReplacesTheDetailsAndRaisesOneEvent()
    {
        Guid id = Guid.NewGuid();
        await SaveAsync(Valid(id));

        ErrorOr<Unit> result = await SaveAsync(new SaveProfileCommand(id, "new@example.com", "Jane", " ", "Roe", "",
            new AddressDto("9 Pine Rd", "Austin", "73301", "TX")));

        Assert.False(result.IsError);
        Customer customer = await LoadAsync(id);
        Assert.Equal(("Jane", null, "Roe"), (customer.FullName.FirstName, customer.FullName.MiddleName, customer.FullName.LastName));
        Assert.Equal("Austin", customer.ShippingAddress.City);
        Assert.Equal("new@example.com", customer.Email);
        Assert.Null(customer.Phone);
        Assert.Equal(2, customer.Version);
        Assert.Equal(["CustomerChangedEvent", "CustomerCreatedEvent"], await EventsAsync(id));
    }

    [Fact]
    public async Task Handle_WithTheSameDetails_RaisesNoEvent()
    {
        Guid id = Guid.NewGuid();
        await SaveAsync(Valid(id));

        ErrorOr<Unit> result = await SaveAsync(Valid(id));

        Assert.False(result.IsError);
        Assert.Equal(1, (await LoadAsync(id)).Version);
        Assert.Single(await EventsAsync(id));
    }

    [Fact]
    public async Task Handle_TwiceAtTheSameTime_LeavesOneCustomer()
    {
        for (int round = 0; round < 10; round++)
        {
            Guid id = Guid.NewGuid();

            ErrorOr<Unit>[] results = await Task.WhenAll(
                SaveAsync(Valid(id)),
                SaveAsync(Valid(id) with { FirstName = "Jane" }));

            Assert.All(results, result => Assert.False(result.IsError));
            Assert.Equal(2, (await LoadAsync(id)).Version);
            Assert.Equal(["CustomerChangedEvent", "CustomerCreatedEvent"], await EventsAsync(id));
        }
    }

    [Fact]
    public async Task Handle_WithTheEmailAndPhoneOfAnEarlierAccount_Succeeds()
    {
        SaveProfileCommand earlier = Valid(Guid.NewGuid());
        await SaveAsync(earlier);

        ErrorOr<Unit> result = await SaveAsync(earlier with { CustomerId = Guid.NewGuid() });

        Assert.False(result.IsError);
    }

    public static TheoryData<string> InvalidFields => new("first name", "long first name", "long middle name", "last name",
        "address", "street", "city", "state", "zip", "long zip", "long phone", "no email", "long email");

    [Theory]
    [MemberData(nameof(InvalidFields))]
    public async Task Handle_WithAnInvalidField_ReturnsAValidationErrorAndSavesNothing(string field)
    {
        Guid id = Guid.NewGuid();
        SaveProfileCommand valid = Valid(id);
        AddressDto address = valid.ShippingAddress!;
        SaveProfileCommand command = field switch
        {
            "first name" => valid with { FirstName = "" },
            "long first name" => valid with { FirstName = new string('a', 51) },
            "long middle name" => valid with { MiddleName = new string('a', 51) },
            "last name" => valid with { LastName = null },
            "address" => valid with { ShippingAddress = null },
            "street" => valid with { ShippingAddress = address with { Street = " " } },
            "city" => valid with { ShippingAddress = address with { City = "" } },
            "state" => valid with { ShippingAddress = address with { State = null! } },
            "zip" => valid with { ShippingAddress = address with { Zip = "" } },
            "long zip" => valid with { ShippingAddress = address with { Zip = new string('1', 11) } },
            "long phone" => valid with { Phone = new string('5', 51) },
            "no email" => valid with { Email = null },
            _ => valid with { Email = new string('a', 243) + "@example.com" }
        };

        ErrorOr<Unit> result = await SaveAsync(command);

        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Empty(await EventsAsync(id));
    }

    [Fact]
    public async Task GetProfile_ReturnsTheOwnDetails_OrNotFoundBeforeTheFirstSave()
    {
        Guid id = Guid.NewGuid();
        await using AsyncServiceScope scope = _fixture.Services.CreateAsyncScope();
        GetProfileQueryHandler handler = scope.ServiceProvider.GetRequiredService<GetProfileQueryHandler>();

        ErrorOr<ProfileResponse> before = await handler.Handle(new GetProfileQuery(id), CancellationToken.None);
        await SaveAsync(Valid(id));
        ErrorOr<ProfileResponse> after = await handler.Handle(new GetProfileQuery(id), CancellationToken.None);

        Assert.Equal(ErrorType.NotFound, before.FirstError.Type);
        Assert.Equal(new ProfileResponse("John", "Q", "Doe", $"{id:N}@example.com", "+15551234567",
            new AddressDto("123 Main St", "Springfield", "62704", "IL")), after.Value);
    }

    private async Task<ErrorOr<Unit>> SaveAsync(SaveProfileCommand command)
    {
        await using AsyncServiceScope scope = _fixture.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<SaveProfileCommandHandler>().Handle(command, CancellationToken.None);
    }

    private async Task<Customer> LoadAsync(Guid id)
    {
        await using AsyncServiceScope scope = _fixture.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<CustomerDbContext>().Customers.AsNoTracking().SingleAsync(c => c.Id == id);
    }

    private async Task<List<string>> EventsAsync(Guid id)
    {
        await using AsyncServiceScope scope = _fixture.Services.CreateAsyncScope();
        string text = id.ToString();

        return await scope.ServiceProvider.GetRequiredService<CustomerDbContext>().OutboxMessages.AsNoTracking()
            .Where(m => m.Content.Contains(text))
            .Select(m => m.Type)
            .OrderBy(type => type)
            .ToListAsync();
    }
}
