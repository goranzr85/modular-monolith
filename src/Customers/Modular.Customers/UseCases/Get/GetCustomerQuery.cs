using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Modular.Customers.Errors;
using Modular.Customers.Models;

namespace Modular.Customers.UseCases.Get;

internal sealed record GetCustomerQuery(Guid Id);

internal sealed record CustomerDetails(Guid Id, string FirstName, string? MiddleName, string LastName, string Email, string? Phone,
    AddressDto ShippingAddress);

internal sealed class GetCustomerQueryHandler
{
    private readonly CustomerDbContext _customerDbContext;

    public GetCustomerQueryHandler(CustomerDbContext customerDbContext)
    {
        _customerDbContext = customerDbContext;
    }

    public async Task<ErrorOr<CustomerDetails>> Handle(GetCustomerQuery query, CancellationToken cancellationToken)
    {
        CustomerDetails? customer = await _customerDbContext.Customers
            .Where(c => c.Id == query.Id)
            .Select(c => new CustomerDetails(c.Id, c.FullName.FirstName, c.FullName.MiddleName, c.FullName.LastName, c.Email, c.Phone,
                new AddressDto(c.ShippingAddress.Street, c.ShippingAddress.City, c.ShippingAddress.Zip, c.ShippingAddress.State)))
            .FirstOrDefaultAsync(cancellationToken);

        return customer is null ? CustomerErrors.CustomerNotFound(query.Id) : customer;
    }
}
