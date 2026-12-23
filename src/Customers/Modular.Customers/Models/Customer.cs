using ErrorOr;
using Modular.Common;
using Modular.Common.Events;
using Modular.Common.User;
using Modular.Customers.Errors;
using Modular.Customers.Models.DomainEvents;
using FullName = Modular.Common.User.FullName;
using Address = Modular.Common.User.Address;

namespace Modular.Customers.Models;

public sealed class Customer : AggregateRoot
{
    public Guid Id { get; private init; }
    public FullName FullName { get; private set; }
    public Address Address { get; private set; }
    public Address? ShippingAddress { get; private set; }
    public Contact Contact { get; private set; }
    public long Version { get; private set; }

    private Customer() { }

    private Customer(Guid id, FullName fullName, Address address, Address? shippingAddress, Contact contact)
    {
        Id = id;
        FullName = fullName;
        Address = address;
        ShippingAddress = shippingAddress;
        Contact = contact;
    }

    internal void ChangeAddress(Address newAddress)
    {
        if (Address.Equals(newAddress))
        {
            return;
        }

        Address = newAddress;

        RaiseChange(state => new CustomerChangedAddressEvent(state));
    }

    internal void ChangeShippingAddress(Address newShipingAddress)
    {
        if (ShippingAddress is not null && ShippingAddress.Equals(newShipingAddress))
        {
            return;
        }

        ShippingAddress = newShipingAddress;

        RaiseChange(state => new CustomerChangedShippingAddressEvent(state));
    }

    internal void ChangeContact(Contact contact)
    {
        if (Contact.Equals(contact))
        {
            return;
        }

        Contact = contact;

        RaiseChange(state => new CustomerChangedContactInformationEvent(state));
    }

    internal ErrorOr<Unit> ChangeFullName(FullName fullName)
    {
        if (fullName is null)
        {
            return CustomerErrors.InvalidFullName();
        }

        FullName = fullName;

        RaiseChange(state => new CustomerChangedNameEvent(state));

        return Unit.Value;
    }

    public static ErrorOr<Customer> Create(FullName fullName, Address address, Address? shippingAddress, Contact contact)
    {
        if (fullName is null)
        {
            return CustomerErrors.InvalidFullName();
        }

        if (address is null)
        {
            return CustomerErrors.InvalidAddress();
        }

        if (contact is null)
        {
            return CustomerErrors.InvalidContact();
        }

        var id = Ulid.NewUlid().ToGuid();
        Customer customer = new(id, fullName, address, shippingAddress ?? address, contact);

        customer.RaiseChange(state => new CustomerCreatedEvent(state));

        return customer;
    }

    private void RaiseChange(Func<CustomerState, IDomainEvent> toEvent)
    {
        Version++;

        Address shippingAddress = ShippingAddress ?? Address;

        RaiseEvent(toEvent(new CustomerState(Id, Version,
            FullName.FirstName, FullName.MiddleName, FullName.LastName,
            Address.Street, Address.City, Address.State, Address.Zip,
            shippingAddress.Street, shippingAddress.City, shippingAddress.State, shippingAddress.Zip,
            Contact.Email, Contact.Phone, Contact.PrimaryContactType)));
    }
}
