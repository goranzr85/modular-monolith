using Modular.Common.Events;
using Modular.Customers.IntegrationEvents;
using Modular.Customers.Models.DomainEvents;

namespace Modular.Customers.Infrastructure;
internal static class DomainToIntegrationEventConverter
{
    internal static IIntegrationEvent Convert(IDomainEvent domainEvent)
    {
        return domainEvent switch
        {
            CustomerCreatedEvent created => ToCustomerChanged(created.Customer),
            CustomerChangedNameEvent changed => ToCustomerChanged(changed.Customer),
            CustomerChangedAddressEvent changed => ToCustomerChanged(changed.Customer),
            CustomerChangedShippingAddressEvent changed => ToCustomerChanged(changed.Customer),
            CustomerChangedContactInformationEvent changed => ToCustomerChanged(changed.Customer),
            _ => throw new InvalidOperationException($"Unknown domain event type: {domainEvent.GetType().Name}")
        };
    }

    private static CustomerChanged ToCustomerChanged(CustomerState customer) => new(customer.Id, customer.Version,
        new FullName(customer.FirstName, customer.MiddleName, customer.LastName),
        new Address(customer.Street, customer.City, customer.State, customer.Zip),
        new Address(customer.ShippingStreet, customer.ShippingCity, customer.ShippingState, customer.ShippingZip),
        new ContactInfo(customer.Email, customer.PhoneNumber, customer.PrimaryContactType));
}
