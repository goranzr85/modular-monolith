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
using Modular.Orders.IntegrationEvents;

namespace Modular.Orders.UseCases.Orders.Cancel;

public sealed class CancelMyOrderEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/my/orders/{id:guid}/cancel", async (Guid id, ClaimsPrincipal user, CancelOrderCommandHandler handler, CancellationToken cancellationToken) =>
        {
            CancelOrderCommand command = new(id, CancellationReason.CanceledByCustomer, user.GetCustomerId());

            ErrorOr<Unit> response = await handler.Handle(command, cancellationToken);

            return response.ToResult(_ => Results.NoContent());
        })
        .WithName("CancelMyOrder")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status204NoContent)
        .Produces(StatusCodes.Status404NotFound)
        .Produces(StatusCodes.Status409Conflict)
        .TraceOrder("id")
        .RequireAuthorization(policy => policy.RequireCustomer(Permissions.OrderOwn));
    }
}
