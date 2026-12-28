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

namespace Modular.Orders.UseCases.Orders.Get;

public sealed class GetMyOrderEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/my/orders/{id:guid}", async (Guid id, ClaimsPrincipal user, GetOrderQueryHandler handler, CancellationToken cancellationToken) =>
        {
            ErrorOr<OrderView> response = await handler.Handle(new GetOrderQuery(id, user.GetCustomerId()), cancellationToken);

            return response.ToResult(Results.Ok);
        })
        .WithName("GetMyOrder")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status404NotFound)
        .TraceOrder("id")
        .RequireAuthorization(policy => policy.RequireCustomer(Permissions.OrderOwn));
    }
}
