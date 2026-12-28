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

namespace Modular.Orders.UseCases.Orders.Get;

public sealed class GetOrderEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/orders/{id:guid}", async (Guid id, GetOrderQueryHandler handler, CancellationToken cancellationToken) =>
        {
            ErrorOr<OrderView> response = await handler.Handle(new GetOrderQuery(id), cancellationToken);

            return response.ToResult(Results.Ok);
        })
        .WithName("GetOrder")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status404NotFound)
        .TraceOrder("id")
        .RequireAuthorization(policy => policy.RequirePermission(Permissions.OrderView));
    }
}
