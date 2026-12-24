using System.Diagnostics;
using Marten;
using Microsoft.Extensions.Logging;
using Modular.Catalog.IntegrationEvents;
using Modular.Common.Events;
using Modular.Warehouse.SourceModels;
using Modular.Warehouse.UseCases.Products.Models;

namespace Modular.Warehouse.UseCases.Products.Changed;

internal sealed class ProductChangedNotificationHandler : IIntegrationEventConsumer<ProductChangedIntegrationEvent>
{
    private readonly IWarehouseStore _documentStore;
    private readonly TimeProvider _dateTimeProvider;
    private readonly ILogger<ProductChangedNotificationHandler> _logger;

    public ProductChangedNotificationHandler(IWarehouseStore documentStore, ILogger<ProductChangedNotificationHandler> logger, TimeProvider dateTimeProvider)
    {
        _documentStore = documentStore;
        _logger = logger;
        _dateTimeProvider = dateTimeProvider;
    }

    public async Task ConsumeAsync(ProductChangedIntegrationEvent message, CancellationToken cancellationToken)
    {
        string sku = message.Sku;

        await using var session = _documentStore.LightweightSession();
        session.CorrelationId = Activity.Current?.Id;

        Product? product = await session.LoadAsync<Product>(sku, cancellationToken);

        if (product is null)
        {
            session.Events.StartStream<Product>(sku,
                new ProductCreated(sku, message.Name, _dateTimeProvider.GetUtcNow(), message.Price, message.Version));
        }
        else if (message.Version > product.CatalogVersion)
        {
            var stream = await session.Events.FetchForWriting<Product>(sku, cancellationToken);
            stream.AppendOne(new ProductDetailsChanged(sku, message.Name, message.Price, message.Version, _dateTimeProvider.GetUtcNow()));
        }
        else
        {
            _logger.LogInformation("Product {Sku} version {Version} is not newer; ignored.", sku, message.Version);
            return;
        }

        await session.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Product {Sku} is at version {Version}.", sku, message.Version);
    }
}
