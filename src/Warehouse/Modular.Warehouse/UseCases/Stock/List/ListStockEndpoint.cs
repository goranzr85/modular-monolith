using Carter;
using ErrorOr;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modular.Authorization;
using Modular.Common;
using Modular.Warehouse.Authorization;

namespace Modular.Warehouse.UseCases.Stock.List;

public sealed class ListStockEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/stock", async (int? page, int? pageSize, string? search, ListStockQueryHandler handler, CancellationToken cancellationToken) =>
        {
            ErrorOr<PagedResult<StockListItem>> response = await handler.Handle(new ListStockQuery(page, pageSize, search), cancellationToken);

            return response.ToResult(Results.Ok);
        })
        .WithName("ListStock")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status400BadRequest)
        .RequireAuthorization(policy => policy.RequirePermission(Permissions.WarehouseView));
    }
}
