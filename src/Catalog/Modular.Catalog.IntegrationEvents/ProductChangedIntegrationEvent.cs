using Modular.Common.Events;

namespace Modular.Catalog.IntegrationEvents;

public sealed record ProductChangedIntegrationEvent(string Sku, string Name, string Description, decimal Price, long Version)
    : IIntegrationEvent;
