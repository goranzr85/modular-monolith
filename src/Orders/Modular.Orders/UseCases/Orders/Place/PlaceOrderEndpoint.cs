using System.Security.Claims;
using Carter;
using ErrorOr;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modular.Authorization;
using Modular.Common;
using Modular.Orders.Authorization;
using Modular.Orders.UseCases.Common;
using Modular.Orders.UseCases.Orders.Models;

namespace Modular.Orders.UseCases.Orders.Place;

internal sealed record PlaceOrderRequest(Guid OrderId, PlaceOrderItem[]? Items, string? Recipient, ShippingAddress? ShippingAddress);

public sealed class PlaceOrderEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/my/orders", async (PlaceOrderRequest request, ClaimsPrincipal user, PlaceOrderCommandHandler handler, CancellationToken cancellationToken) =>
        {
            PlaceOrderCommand command = new(request.OrderId, user.GetCustomerId(), request.Items, request.Recipient, request.ShippingAddress);

            ErrorOr<PlacedOrder> response = await handler.Handle(command, cancellationToken);

            return response.ToResult(placed => placed.IsNew
                ? Results.Created($"/api/my/orders/{placed.Order.Id}", placed.Order)
                : Results.Ok(placed.Order));
        })
        .WithName("PlaceOrder")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status201Created)
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status409Conflict)
        .RequireAuthorization(policy => policy.RequireCustomer(Permissions.OrderPlace));
    }
}
