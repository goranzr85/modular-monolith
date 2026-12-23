using ErrorOr;
using Modular.Catalog.Errors;
using Modular.Catalog.UseCases.Change.DomainEvents;
using Modular.Catalog.UseCases.Create.DomainEvents;
using Modular.Common;

namespace Modular.Catalog;

public sealed class Product : AggregateRoot
{
    public string Sku { get; private set; }
    public string Name { get; private set; }
    public string Description { get; private set; }
    public Price Price { get; private set; }
    public long Version { get; private set; }

    private Product(string sku, string name, string description, Price price)
    {
        Sku = sku;
        Name = name;
        Description = description;
        Price = price;
    }

    internal static ErrorOr<Product> Create(string sku, string name, string description, Price price)
    {
        if (string.IsNullOrEmpty(sku))
        {
            return ProductErrors.InvalidSku();
        }

        if (string.IsNullOrEmpty(name))
        {
            return ProductErrors.InvalidName();
        }

        if (string.IsNullOrEmpty(description))
        {
            return ProductErrors.InvalidDescription();
        }

        if (price is null)
        {
            return ProductErrors.InvalidPrice();
        }

        var product = new Product(sku, name, description, price) { Version = 1 };

        product.RaiseEvent(new ProductCreatedEvent(sku, name, description, price, product.Version));

        return product;
    }

    internal void Change(string name, string description, Price price)
    {
        Name = name;
        Description = description;
        Price = price;
        Version++;

        RaiseEvent(new ProductChangedEvent(Sku, name, description, price, Version));
    }
}
