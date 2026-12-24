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

namespace Modular.Orders.UseCases.Orders.List;

public sealed class ListOrdersEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/orders", async (int? page, int? pageSize, string? search, OrderState? state, Guid? customerId,
            ListOrdersQueryHandler handler, CancellationToken cancellationToken) =>
        {
            ErrorOr<PagedResult<OrderListItem>> response =
                await handler.Handle(new ListOrdersQuery(page, pageSize, search, state, customerId), cancellationToken);

            return response.ToResult(Results.Ok);
        })
        .WithName("ListOrders")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status400BadRequest)
        .RequireAuthorization(policy => policy.RequirePermission(Permissions.OrderView));
    }
}
