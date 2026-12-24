using System.Text.Json;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Modular.Common;
using Modular.Common.Messaging;
using Modular.Warehouse.IntegrationEvents;
using Modular.Warehouse.SourceModels;
using Modular.Warehouse.UseCases.Products.Adjusted.Decreased;
using Modular.Warehouse.UseCases.Products.Models;
using Modular.Warehouse.UseCases.Stock.Availability;
using Modular.Warehouse.UseCases.Stock.Get;
using RabbitMQ.Client;
using Xunit;

namespace Modular.Warehouse.IntegrationTests;

public sealed class ReservationTests : IClassFixture<ReservationFixture>
{
    private readonly ReservationFixture _warehouse;

    public ReservationTests(ReservationFixture warehouse)
    {
        _warehouse = warehouse;
    }

    [Fact]
    public async Task AnOrderForAvailableProducts_IsReserved_AndTheAnswerIsPublished()
    {
        string first = await _warehouse.SeedAsync(8);
        string second = await _warehouse.SeedAsync(2);
        Guid orderId = Guid.NewGuid();
        Func<Task<BasicGetResult?>> next = await _warehouse.ListenAsync<StockReservedIntegrationEvent>();

        await _warehouse.Publisher.PublishAsync(ReservationFixture.Request(orderId, (first, 3), (second, 2)));

        StockReservedIntegrationEvent? answer = await AnswerAsync<StockReservedIntegrationEvent>(next, a => a.OrderId == orderId);
        Assert.NotNull(answer);
        await AssertStockAsync(first, onHand: 8, reserved: 3);
        await AssertStockAsync(second, onHand: 2, reserved: 2);
    }

    [Fact]
    public async Task WhenOneItemIsMissing_NothingIsReserved_AndTheAnswerNamesIt()
    {
        string plenty = await _warehouse.SeedAsync(8);
        string few = await _warehouse.SeedAsync(1);
        Guid orderId = Guid.NewGuid();
        Func<Task<BasicGetResult?>> next = await _warehouse.ListenAsync<StockReservationRejectedIntegrationEvent>();

        await _warehouse.Publisher.PublishAsync(ReservationFixture.Request(orderId, (plenty, 3), (few, 2)));

        StockReservationRejectedIntegrationEvent? answer =
            await AnswerAsync<StockReservationRejectedIntegrationEvent>(next, a => a.OrderId == orderId);
        Assert.NotNull(answer);
        Assert.Equal([few], answer.MissingSkus);
        await AssertStockAsync(plenty, onHand: 8, reserved: 0);
        await AssertStockAsync(few, onHand: 1, reserved: 0);
    }

    [Fact]
    public async Task TwoOrdersForTheLastPiece_ExactlyOneGetsIt()
    {
        for (int round = 0; round < 10; round++)
        {
            string sku = await _warehouse.SeedAsync(1);
            Guid[] orders = [Guid.NewGuid(), Guid.NewGuid()];

            await Task.WhenAll(orders.Select(order => _warehouse.ReserveAsync(order, (sku, 1))));

            object[] outcomes = [.. await _warehouse.EventsAsync(orders[0]), .. await _warehouse.EventsAsync(orders[1])];
            Assert.Single(outcomes.OfType<ReservationMade>());
            Assert.Single(outcomes.OfType<ReservationRejected>());
            await AssertStockAsync(sku, onHand: 1, reserved: 1);
        }
    }

    [Fact]
    public async Task ARepeatedRequest_ChangesNothing()
    {
        string sku = await _warehouse.SeedAsync(5);
        Guid orderId = Guid.NewGuid();

        await _warehouse.ReserveAsync(orderId, (sku, 2));
        await _warehouse.ReserveAsync(orderId, (sku, 2));

        await AssertStockAsync(sku, onHand: 5, reserved: 2);
        Assert.Single(await _warehouse.EventsAsync(orderId));
    }

    [Fact]
    public async Task ARejectedOrder_IsNotReservedLater_AndItsCancellationChangesNothing()
    {
        string sku = await _warehouse.SeedAsync(1);
        Guid winner = Guid.NewGuid();
        Guid rejected = Guid.NewGuid();
        await _warehouse.ReserveAsync(winner, (sku, 1));
        await _warehouse.ReserveAsync(rejected, (sku, 1));
        await _warehouse.CancelAsync(winner);

        await _warehouse.CancelAsync(rejected);
        await _warehouse.ReserveAsync(rejected, (sku, 1));

        await AssertStockAsync(sku, onHand: 1, reserved: 0);
        Assert.IsType<ReservationRejected>(Assert.Single(await _warehouse.EventsAsync(rejected)));
    }

    [Fact]
    public async Task ACancellation_ReleasesTheStockOnce()
    {
        string sku = await _warehouse.SeedAsync(5);
        Guid canceled = Guid.NewGuid();
        await _warehouse.ReserveAsync(canceled, (sku, 2));
        await _warehouse.ReserveAsync(Guid.NewGuid(), (sku, 1));

        await _warehouse.CancelAsync(canceled);
        await _warehouse.CancelAsync(canceled);
        await _warehouse.ReserveAsync(canceled, (sku, 2));

        await AssertStockAsync(sku, onHand: 5, reserved: 1);
        Assert.Equal(2, (await _warehouse.EventsAsync(canceled)).Length);
    }

    [Fact]
    public async Task ACancellationBeforeTheRequest_LeavesNothingReserved()
    {
        string sku = await _warehouse.SeedAsync(5);
        Guid orderId = Guid.NewGuid();

        await _warehouse.CancelAsync(orderId);
        await _warehouse.ReserveAsync(orderId, (sku, 2));

        await AssertStockAsync(sku, onHand: 5, reserved: 0);
        Assert.IsType<ReservationClosed>(Assert.Single(await _warehouse.EventsAsync(orderId)));
    }

    [Fact]
    public async Task AnUnknownProduct_IsAnErrorAndReservesNothing()
    {
        string sku = await _warehouse.SeedAsync(5);
        Guid orderId = Guid.NewGuid();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _warehouse.ReserveAsync(orderId, (sku, 1), (WarehouseTestHelpers.NewSku(), 1)));

        await AssertStockAsync(sku, onHand: 5, reserved: 0);
        Assert.Empty(await _warehouse.EventsAsync(orderId));
    }

    [Fact]
    public async Task AWriteOffBelowTheReservedQuantity_IsRefusedAndNamesTheOrders()
    {
        string sku = await _warehouse.SeedAsync(5);
        Guid orderId = Guid.NewGuid();
        await _warehouse.ReserveAsync(orderId, (sku, 3));

        ErrorOr<Unit> refused = await WriteOffAsync(sku, 3);
        ErrorOr<Unit> accepted = await WriteOffAsync(sku, 2);

        Assert.Equal(ErrorType.Conflict, refused.FirstError.Type);
        Assert.Equal("Product.StockIsReserved", refused.FirstError.Code);
        Assert.Contains(orderId.ToString()[..8], refused.FirstError.Description, StringComparison.Ordinal);
        Assert.Equal([orderId], (Guid[])refused.FirstError.Metadata!["orderIds"]);
        Assert.False(accepted.IsError);
        await AssertStockAsync(sku, onHand: 3, reserved: 3);
    }

    [Fact]
    public async Task AWriteOffAndAReservationAtTheSameTime_NeverReserveMoreThanIsOnHand()
    {
        for (int round = 0; round < 10; round++)
        {
            string sku = await _warehouse.SeedAsync(1);

            await Task.WhenAll(_warehouse.ReserveAsync(Guid.NewGuid(), (sku, 1)), WriteOffAsync(sku, 1));

            Product product = await _warehouse.LoadAsync(sku);
            Assert.True(product.Reserved <= product.Quantity);
        }
    }

    [Fact]
    public async Task Queries_ShowReservedStockToOperatorsAndLabelWhatIsAvailable()
    {
        string sku = await _warehouse.SeedAsync(6);
        Guid orderId = Guid.NewGuid();
        await _warehouse.ReserveAsync(orderId, (sku, 6));
        await using AsyncServiceScope scope = _warehouse.Services.CreateAsyncScope();

        ErrorOr<StockDetails> stock = await scope.ServiceProvider.GetRequiredService<GetStockQueryHandler>()
            .Handle(new GetStockQuery(sku), CancellationToken.None);
        ErrorOr<List<ProductAvailability>> labels = await scope.ServiceProvider.GetRequiredService<GetAvailabilityQueryHandler>()
            .Handle(new GetAvailabilityQuery([sku]), CancellationToken.None);

        Assert.Equal((6u, 6u, 0u), (stock.Value.OnHand, stock.Value.Reserved, stock.Value.Available));
        Assert.Equal([new StockReservation(orderId, 6)], stock.Value.Reservations);
        Assert.Equal([new ProductAvailability(sku, StockLabel.OutOfStock)], labels.Value);
    }

    private async Task<ErrorOr<Unit>> WriteOffAsync(string sku, uint quantity)
    {
        await using AsyncServiceScope scope = _warehouse.Services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<ManualProductStockDecreaseCommandHandler>()
            .Handle(new ManualProductStockDecreaseCommand(sku, quantity, "Damaged goods"), CancellationToken.None);
    }

    private async Task AssertStockAsync(string sku, uint onHand, uint reserved)
    {
        Product product = await _warehouse.LoadAsync(sku);

        Assert.Equal((onHand, reserved, onHand - reserved), (product.Quantity, product.Reserved, product.Available));
    }

    private static Task<TMessage?> AnswerAsync<TMessage>(Func<Task<BasicGetResult?>> next, Func<TMessage, bool> isAnswer)
        where TMessage : class =>
        Eventually.WaitForAsync(async () =>
        {
            BasicGetResult? received = await next();
            TMessage? message = received is null
                ? null
                : JsonSerializer.Deserialize<TMessage>(received.Body.Span, RabbitMqJsonOptions.Default);

            return message is not null && isAnswer(message) ? message : null;
        }, TimeSpan.FromSeconds(30));
}
