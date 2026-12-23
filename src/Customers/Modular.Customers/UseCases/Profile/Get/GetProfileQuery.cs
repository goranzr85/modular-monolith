using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Modular.Customers.Errors;
using Modular.Customers.Models;

namespace Modular.Customers.UseCases.Profile.Get;

internal sealed record GetProfileQuery(Guid CustomerId);

internal sealed record ProfileResponse(string FirstName, string? MiddleName, string LastName, string Email, string? Phone, AddressDto ShippingAddress);

internal sealed class GetProfileQueryHandler
{
    private readonly CustomerDbContext _customerDbContext;

    public GetProfileQueryHandler(CustomerDbContext customerDbContext)
    {
        _customerDbContext = customerDbContext;
    }

    public async Task<ErrorOr<ProfileResponse>> Handle(GetProfileQuery query, CancellationToken cancellationToken)
    {
        ProfileResponse? profile = await _customerDbContext.Customers
            .Where(c => c.Id == query.CustomerId)
            .Select(c => new ProfileResponse(c.FullName.FirstName, c.FullName.MiddleName, c.FullName.LastName, c.Email, c.Phone,
                new AddressDto(c.ShippingAddress.Street, c.ShippingAddress.City, c.ShippingAddress.Zip, c.ShippingAddress.State)))
            .FirstOrDefaultAsync(cancellationToken);

        return profile is null ? CustomerErrors.ProfileNotFound() : profile;
    }
}
