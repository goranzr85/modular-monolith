namespace Modular.Warehouse.SourceModels;

public record class ProductCreated(string Sku, string Name, DateTimeOffset OccuredOnUtc, decimal Price = 0, long Version = 0);

public sealed record ProductDetailsChanged(string Sku, string Name, decimal Price, long Version, DateTimeOffset OccuredOnUtc);

public sealed record ProductReceived(string Sku, uint Quantity, DateTimeOffset OccuredOnUtc);

public sealed record IncreasedProductQuantity(string Sku, uint Quantity, string Reason, DateTimeOffset OccuredOnUtc);

public sealed record DecreasedProductQuantity(string Sku, uint Quantity, string Reason, DateTimeOffset OccuredOnUtc);

public sealed record ProductDelisted(string Sku, DateTimeOffset OccuredOnUtc);

public sealed record ProductReserved(string Sku, Guid OrderId, uint Quantity, DateTimeOffset OccuredOnUtc);

public sealed record ReservedProductShipped(string Sku, Guid OrderId, uint Quantity, DateTimeOffset OccuredOnUtc);

public sealed record ProductReservationReleased(string Sku, Guid OrderId, DateTimeOffset OccuredOnUtc);
