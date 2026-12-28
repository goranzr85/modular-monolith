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

namespace Modular.Orders.UseCases.Orders.Ship;

public sealed class ShipOrderEndpoint : ICarterModule
{
    private const string UnknownOperator = "unknown";

    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/orders/{id:guid}/ship", async (Guid id, ClaimsPrincipal user, ShipOrderCommandHandler handler, CancellationToken cancellationToken) =>
        {
            string shippedBy = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub") ?? UnknownOperator;

            ErrorOr<Unit> response = await handler.Handle(new ShipOrderCommand(id, shippedBy), cancellationToken);

            return response.ToResult(_ => Results.NoContent());
        })
        .WithName("ShipOrder")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status204NoContent)
        .Produces(StatusCodes.Status404NotFound)
        .Produces(StatusCodes.Status409Conflict)
        .TraceOrder("id")
        .RequireAuthorization(policy => policy.RequirePermission(Permissions.OrderShip));
    }
}
