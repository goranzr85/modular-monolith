using Carter;
using ErrorOr;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modular.Authorization;
using Modular.Common;
using Modular.Warehouse.Authorization;

namespace Modular.Warehouse.UseCases.Stock.Get;

public sealed class GetStockEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/stock/{sku}", async (string sku, GetStockQueryHandler handler, CancellationToken cancellationToken) =>
        {
            ErrorOr<StockDetails> response = await handler.Handle(new GetStockQuery(sku), cancellationToken);

            return response.ToResult(Results.Ok);
        })
        .WithName("GetStock")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status404NotFound)
        .RequireAuthorization(policy => policy.RequirePermission(Permissions.WarehouseView));
    }
}
