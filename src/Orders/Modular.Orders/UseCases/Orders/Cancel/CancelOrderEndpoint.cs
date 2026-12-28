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

public sealed class CancelOrderEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/orders/{id:guid}/cancel", async (Guid id, CancelOrderCommandHandler handler, CancellationToken cancellationToken) =>
        {
            ErrorOr<Unit> response = await handler.Handle(new CancelOrderCommand(id, CancellationReason.CanceledByOperator), cancellationToken);

            return response.ToResult(_ => Results.NoContent());
        })
        .WithName("CancelOrder")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status204NoContent)
        .Produces(StatusCodes.Status404NotFound)
        .Produces(StatusCodes.Status409Conflict)
        .TraceOrder("id")
        .RequireAuthorization(policy => policy.RequirePermission(Permissions.OrderCancel));
    }
}
