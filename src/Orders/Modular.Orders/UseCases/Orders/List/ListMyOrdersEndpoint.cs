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

namespace Modular.Orders.UseCases.Orders.List;

public sealed class ListMyOrdersEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/my/orders", async (int? page, int? pageSize, ClaimsPrincipal user, ListOrdersQueryHandler handler, CancellationToken cancellationToken) =>
        {
            ErrorOr<PagedResult<OrderListItem>> response =
                await handler.Handle(new ListOrdersQuery(page, pageSize, CustomerId: user.GetCustomerId()), cancellationToken);

            return response.ToResult(Results.Ok);
        })
        .WithName("ListMyOrders")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status400BadRequest)
        .RequireAuthorization(policy => policy.RequireCustomer(Permissions.OrderOwn));
    }
}
