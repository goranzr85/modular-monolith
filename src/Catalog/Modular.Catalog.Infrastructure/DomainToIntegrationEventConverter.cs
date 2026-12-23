using Modular.Catalog.IntegrationEvents;
using Modular.Catalog.UseCases.Change.DomainEvents;
using Modular.Catalog.UseCases.Create.DomainEvents;
using Modular.Common.Events;

namespace Modular.Catalog.Infrastructure;
internal static class DomainToIntegrationEventConverter
{
    internal static IIntegrationEvent Convert(IDomainEvent domainEvent)
    {
        return domainEvent switch
        {
            ProductCreatedEvent created => new ProductChangedIntegrationEvent(created.Sku, created.Name, created.Description, created.Price, created.Version),
            ProductChangedEvent changed => new ProductChangedIntegrationEvent(changed.Sku, changed.Name, changed.Description, changed.Price, changed.Version),
            _ => throw new InvalidOperationException($"Unknown domain event type: {domainEvent.GetType().Name}")
        };
    }

}
