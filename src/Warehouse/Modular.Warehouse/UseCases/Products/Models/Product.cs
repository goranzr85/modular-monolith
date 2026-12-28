using System.Text.Json.Serialization;
using ErrorOr;
using JasperFx;
using Modular.Common;
using Modular.Warehouse.Errors;
using Modular.Warehouse.SourceModels;

namespace Modular.Warehouse.UseCases.Products.Models;

public sealed class Product
{
    [Identity]
    public required string Sku { get; set; }
    public required string Name { get; set; }
    public uint Quantity { get; set; }
    public decimal Price { get; set; }
    public long CatalogVersion { get; set; }
    public bool IsDelisted { get; set; }
    public Dictionary<Guid, uint> Reservations { get; set; } = [];

    [JsonIgnore]
    public uint Reserved => (uint)Reservations.Values.Sum(quantity => quantity);

    [JsonIgnore]
    public uint Available => Quantity - Reserved;

    public void Apply(ProductCreated productCreated)
    {
        Sku = productCreated.Sku;
        Name = productCreated.Name;
        Price = productCreated.Price;
        CatalogVersion = productCreated.Version;
        Quantity = 0;
    }

    public void Apply(ProductDetailsChanged productDetailsChanged)
    {
        Name = productDetailsChanged.Name;
        Price = productDetailsChanged.Price;
        CatalogVersion = productDetailsChanged.Version;
    }

    public void Apply(ProductReceived productReceived)
    {
        Quantity += productReceived.Quantity;
    }
    
    public void Apply(IncreasedProductQuantity productQuantityIncreased)
    {
        Quantity += productQuantityIncreased.Quantity;
    }

    public void Apply(DecreasedProductQuantity decreasedProductQuantity)
    {
        Quantity -= decreasedProductQuantity.Quantity;
    }

    public void Apply(ProductDelisted productDelisted)
    {
        IsDelisted = true;
    }

    public void Apply(ProductReserved productReserved)
    {
        Reservations[productReserved.OrderId] = productReserved.Quantity;
    }

    public void Apply(ProductReservationReleased productReservationReleased)
    {
        Reservations.Remove(productReservationReleased.OrderId);
    }

    public void Apply(ReservedProductShipped reservedProductShipped)
    {
        Quantity -= reservedProductShipped.Quantity;
        Reservations.Remove(reservedProductShipped.OrderId);
    }

    public ErrorOr<Unit> CanDecrease(uint quantity)
    {
        if (Quantity < quantity)
        {
            return ProductErrors.NotEnoughQuantity();
        }

        if (Available < quantity)
        {
            return ProductErrors.StockIsReserved(Sku, Available, Reservations.Keys);
        }

        return Unit.Value;
    }
}
