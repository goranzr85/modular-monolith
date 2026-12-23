using ErrorOr;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Modular.Catalog.IntegrationEvents;
using Modular.Common;
using Modular.Common.Events;
using Modular.Orders.UseCases.Common;

namespace Modular.Orders.UseCases.Products.Changed;

internal sealed class ProductChangedEventHandler : IIntegrationEventConsumer<ProductChangedIntegrationEvent>
{
    private readonly OrderDbContext _orderDbContext;
    private readonly ILogger<ProductChangedEventHandler> _logger;

    public ProductChangedEventHandler(OrderDbContext orderDbContext, ILogger<ProductChangedEventHandler> logger)
    {
        _orderDbContext = orderDbContext;
        _logger = logger;
    }

    public async Task ConsumeAsync(ProductChangedIntegrationEvent message, CancellationToken cancellationToken)
    {
        Product? product = await _orderDbContext.Products.SingleOrDefaultAsync(p => p.SKU == message.Sku, cancellationToken);

        if (product is not null && message.Version <= product.Version)
        {
            _logger.LogInformation("Product {Sku} version {Version} is not newer; ignored.", message.Sku, message.Version);
            return;
        }

        ErrorOr<Unit> result;

        if (product is null)
        {
            ErrorOr<Product> productResult = Product.Create(message.Sku, message.Name, message.Description, new Price(message.Price));

            if (productResult.IsError)
            {
                _logger.LogError("Product {Sku} not created: {Error}.", message.Sku, productResult.FirstError.Description);
                return;
            }

            product = productResult.Value;
            _orderDbContext.Products.Add(product);
            result = Unit.Value;
        }
        else
        {
            result = product.Change(message.Name, message.Description);

            if (!result.IsError)
            {
                result = product.ChangePrice(new Price(message.Price));
            }
        }

        if (result.IsError)
        {
            _logger.LogError("Product {Sku} not changed: {Error}.", message.Sku, result.FirstError.Description);
            return;
        }

        product.MarkVersion(message.Version);
        await _orderDbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Product {Sku} is at version {Version}.", message.Sku, message.Version);
    }
}
