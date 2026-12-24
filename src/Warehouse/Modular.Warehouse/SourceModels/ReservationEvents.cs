namespace Modular.Warehouse.SourceModels;

public sealed record ReservedItem(string Sku, uint Quantity);

public sealed record ReservationMade(Guid OrderId, ReservedItem[] Items, DateTimeOffset OccuredOnUtc);

public sealed record ReservationRejected(Guid OrderId, string[] MissingSkus, DateTimeOffset OccuredOnUtc);

public sealed record ReservationClosed(Guid OrderId, DateTimeOffset OccuredOnUtc);
