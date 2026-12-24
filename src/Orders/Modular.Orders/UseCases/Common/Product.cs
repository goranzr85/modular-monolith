using JasperFx;

namespace Modular.Orders.UseCases.Common;

public sealed class Product
{
    [Identity]
    public required string Sku { get; set; }
    public required string Name { get; set; }
    public decimal Price { get; set; }
    public long Version { get; set; }
}
