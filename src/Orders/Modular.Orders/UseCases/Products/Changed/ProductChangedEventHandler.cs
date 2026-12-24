using Marten;
using Microsoft.Extensions.Logging;
using Modular.Catalog.IntegrationEvents;
using Modular.Common.Events;
using Modular.Orders.UseCases.Common;

namespace Modular.Orders.UseCases.Products.Changed;

internal sealed class ProductChangedEventHandler : IIntegrationEventConsumer<ProductChangedIntegrationEvent>
{
    private readonly IOrderStore _store;
    private readonly ILogger<ProductChangedEventHandler> _logger;

    public ProductChangedEventHandler(IOrderStore store, ILogger<ProductChangedEventHandler> logger)
    {
        _store = store;
        _logger = logger;
    }

    public async Task ConsumeAsync(ProductChangedIntegrationEvent message, CancellationToken cancellationToken)
    {
        await using IDocumentSession session = _store.LightweightSession();
        Product? product = await session.LoadAsync<Product>(message.Sku, cancellationToken);

        if (product is not null && message.Version <= product.Version)
        {
            _logger.LogInformation("Product {Sku} version {Version} is not newer; ignored.", message.Sku, message.Version);
            return;
        }

        product ??= new Product { Sku = message.Sku, Name = message.Name };
        product.Name = message.Name;
        product.Price = message.Price;
        product.Version = message.Version;

        session.Store(product);
        await session.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Product {Sku} is at version {Version}.", message.Sku, message.Version);
    }
}
