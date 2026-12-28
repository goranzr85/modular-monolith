using System.Diagnostics;
using ErrorOr;
using FluentValidation;
using Marten;
using Marten.Exceptions;
using Microsoft.Extensions.Logging;
using Modular.Common;
using Modular.Common.User.Configuration;
using Modular.Orders.Errors;
using Modular.Orders.UseCases.Common;
using Modular.Orders.UseCases.Orders.Models;

namespace Modular.Orders.UseCases.Orders.Place;

internal sealed class PlaceOrderCommandValidator : AbstractValidator<PlaceOrderCommand>
{
    private const int MaxItems = 50;
    private const int MaxQuantity = 99;
    private const int RecipientMaxLength = 200;

    public PlaceOrderCommandValidator()
    {
        RuleFor(o => o.OrderId).NotEmpty();
        RuleFor(o => o.Recipient).NotEmpty().MaximumLength(RecipientMaxLength);

        RuleFor(o => o.Items).Cascade(CascadeMode.Stop)
            .Must(items => items is { Length: >= 1 and <= MaxItems }).WithMessage($"An order has 1 to {MaxItems} items.")
            .Must(items => items!.All(item => !string.IsNullOrWhiteSpace(item?.Sku))).WithMessage("Every item needs a SKU.")
            .Must(items => items!.All(item => item.Quantity is >= 1 and <= MaxQuantity))
            .WithMessage($"The quantity of an item must be from 1 to {MaxQuantity}.")
            .Must(items => items!.DistinctBy(item => item.Sku, StringComparer.Ordinal).Count() == items!.Length)
            .WithMessage("A product can be in an order only once.");

        RuleFor(o => o.ShippingAddress).NotNull().ChildRules(address =>
        {
            address.RuleFor(a => a!.Street).NotEmpty().MaximumLength(AddressConfiguration.StreetMaxLength);
            address.RuleFor(a => a!.City).NotEmpty().MaximumLength(AddressConfiguration.CityMaxLength);
            address.RuleFor(a => a!.State).NotEmpty().MaximumLength(AddressConfiguration.StateMaxLength);
            address.RuleFor(a => a!.Zip).NotEmpty().MaximumLength(AddressConfiguration.ZipMaxLength);
        });
    }
}

internal sealed record PlaceOrderItem(string Sku, int Quantity, decimal Price);

internal sealed record PlaceOrderCommand(Guid OrderId, Guid CustomerId, PlaceOrderItem[]? Items, string? Recipient, ShippingAddress? ShippingAddress);

internal sealed record PlacedOrder(OrderView Order, bool IsNew);

internal sealed class PlaceOrderCommandHandler
{
    private const decimal SmallestTotal = 0.50m;
    private const decimal LargestTotal = 999_999.99m;

    private readonly IOrderStore _store;
    private readonly IValidator<PlaceOrderCommand> _validator;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<PlaceOrderCommandHandler> _logger;

    public PlaceOrderCommandHandler(IOrderStore store, IValidator<PlaceOrderCommand> validator, TimeProvider timeProvider,
        ILogger<PlaceOrderCommandHandler> logger)
    {
        _store = store;
        _validator = validator;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<ErrorOr<PlacedOrder>> Handle(PlaceOrderCommand command, CancellationToken cancellationToken)
    {
        using IDisposable? orderScope = OrderTracing.Continue(_logger, command.OrderId);

        List<Error> validationErrors = await _validator.GetValidationErrorsAsync(command, cancellationToken);

        if (validationErrors.Count > 0)
        {
            return validationErrors;
        }

        if (await FindAsync(command.OrderId, cancellationToken) is { } existing)
        {
            return Repeated(existing, command.CustomerId);
        }

        await using IDocumentSession session = _store.LightweightSession();
        session.CorrelationId = Activity.Current?.Id;

        ErrorOr<OrderItem[]> items = await PriceAsync(session, command.Items!, cancellationToken);

        if (items.IsError)
        {
            return items.Errors;
        }

        decimal total = items.Value.Sum(item => item.Price * item.Quantity);

        if (total is < SmallestTotal or > LargestTotal)
        {
            return OrderErrors.TotalOutOfRange(SmallestTotal, LargestTotal);
        }

        session.Events.StartStream<Order>(command.OrderId, new OrderPlaced(command.OrderId, command.CustomerId, items.Value,
            command.Recipient!.Trim(), command.ShippingAddress!, total, _timeProvider.GetUtcNow()));

        try
        {
            await session.SaveChangesAsync(cancellationToken);
        }
        catch (ExistingStreamIdCollisionException)
        {
            return Repeated((await FindAsync(command.OrderId, cancellationToken))!, command.CustomerId);
        }

        _logger.LogInformation("Order {OrderId} was placed.", command.OrderId);

        return new PlacedOrder((await FindAsync(command.OrderId, cancellationToken))!, true);
    }

    private static async Task<ErrorOr<OrderItem[]>> PriceAsync(IDocumentSession session, PlaceOrderItem[] items, CancellationToken cancellationToken)
    {
        IReadOnlyList<Product> products = await session.LoadManyAsync<Product>(cancellationToken, items.Select(item => item.Sku).ToArray());
        Dictionary<string, Product> bySku = products.ToDictionary(product => product.Sku, StringComparer.Ordinal);
        string[] unknownSkus = items.Select(item => item.Sku).Where(sku => !bySku.ContainsKey(sku)).ToArray();

        if (unknownSkus.Length > 0)
        {
            return OrderErrors.UnknownProducts(unknownSkus);
        }

        if (items.Any(item => item.Price != bySku[item.Sku].Price))
        {
            return OrderErrors.PricesChanged(items.Select(item => new CurrentPrice(item.Sku, bySku[item.Sku].Price)).ToArray());
        }

        return items
            .Select(item => new OrderItem(item.Sku, bySku[item.Sku].Name, bySku[item.Sku].Price, (uint)item.Quantity))
            .ToArray();
    }

    private async Task<OrderView?> FindAsync(Guid orderId, CancellationToken cancellationToken)
    {
        await using IQuerySession session = _store.QuerySession();

        return await session.LoadAsync<OrderView>(orderId, cancellationToken);
    }

    private static ErrorOr<PlacedOrder> Repeated(OrderView existing, Guid customerId) => existing.CustomerId == customerId
        ? new PlacedOrder(existing, false)
        : OrderErrors.IdIsTaken();
}
