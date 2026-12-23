using Modular.Common.Events;
using Modular.Customers.IntegrationEvents;
using DomainEvents = Modular.Customers.Models.DomainEvents;

namespace Modular.Customers.Infrastructure;
internal static class DomainToIntegrationEventConverter
{
    internal static IIntegrationEvent Convert(IDomainEvent domainEvent)
    {
        return domainEvent switch
        {
            DomainEvents.CustomerCreatedEvent created => new CustomerCreatedEvent(created.Id,
                new FullName(created.FirstName, created.MiddleName, created.LastName),
                new Address(created.Street, created.City, created.State, created.Zip),
                new ContactInfo(created.Email, created.PhoneNumber, created.PrimaryContactType)),
            DomainEvents.CustomerChangedNameEvent changed => new CustomerChangedNameEvent(changed.CustomerId,
                new FullName(changed.FirstName, changed.MiddleName, changed.LastName)),
            DomainEvents.CustomerChangedShippingAddressEvent changed => new CustomerChangedShippingAddressEvent(changed.CustomerId,
                new Address(changed.Street, changed.City, changed.State, changed.Zip)),
            DomainEvents.CustomerChangedContactInformationEvent changed => new CustomerChangedContactInformationEvent(changed.CustomerId,
                new ContactInfo(changed.Email, changed.PhoneNumber, changed.PrimaryContactType)),
            _ => throw new InvalidOperationException($"Unknown domain event type: {domainEvent.GetType().Name}")
        };
    }
}
