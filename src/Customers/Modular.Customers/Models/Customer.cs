using Modular.Common;
using Modular.Common.User;
using Modular.Customers.Models.DomainEvents;

namespace Modular.Customers.Models;

public sealed class Customer : AggregateRoot
{
    public Guid Id { get; private init; }
    public FullName FullName { get; private set; } = null!;
    public Address ShippingAddress { get; private set; } = null!;
    public string Email { get; private set; } = null!;
    public string? Phone { get; private set; }
    public long Version { get; private set; }

    private Customer() { }

    // The id is the Keycloak user id, see docs/adr/0003-customer-id-is-keycloak-user-id.md.
    internal static Customer Create(Guid id, FullName fullName, Address shippingAddress, string email, string? phone)
    {
        Customer customer = new()
        {
            Id = id,
            FullName = fullName,
            ShippingAddress = shippingAddress,
            Email = email,
            Phone = phone,
            Version = 1
        };

        customer.RaiseEvent(new CustomerCreatedEvent(customer.ToState()));

        return customer;
    }

    internal void Change(FullName fullName, Address shippingAddress, string email, string? phone)
    {
        CustomerState before = ToState();

        FullName = fullName;
        ShippingAddress = shippingAddress;
        Email = email;
        Phone = phone;

        if (ToState() == before)
        {
            return;
        }

        Version++;
        RaiseEvent(new CustomerChangedEvent(ToState()));
    }

    private CustomerState ToState() => new(Id, Version, FullName.FirstName, FullName.MiddleName, FullName.LastName,
        ShippingAddress.Street, ShippingAddress.City, ShippingAddress.State, ShippingAddress.Zip, Email, Phone);
}
