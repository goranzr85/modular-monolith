using Carter;
using ErrorOr;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modular.Common;

namespace Modular.Catalog.UseCases.List;

public sealed class ListProductsEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/products", async (int? page, int? pageSize, string? search, ListProductsQueryHandler handler, CancellationToken cancellationToken) =>
        {
            ErrorOr<PagedResult<ProductListItem>> response = await handler.Handle(new ListProductsQuery(page, pageSize, search), cancellationToken);

            return response.ToResult(Results.Ok);
        })
        .WithName("ListProducts")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status400BadRequest)
        .AllowAnonymous();
    }
}
