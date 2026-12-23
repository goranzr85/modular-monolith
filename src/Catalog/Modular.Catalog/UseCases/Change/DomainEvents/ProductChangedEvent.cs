using Modular.Common;
using Modular.Common.Events;

namespace Modular.Catalog.UseCases.Change.DomainEvents;

public sealed record ProductChangedEvent(string Sku, string Name, string Description, Price Price, long Version) : IDomainEvent;
