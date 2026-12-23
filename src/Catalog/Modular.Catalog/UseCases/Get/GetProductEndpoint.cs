using Carter;
using ErrorOr;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modular.Common;

namespace Modular.Catalog.UseCases.Get;

public sealed class GetProductEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/products/{sku}", async (string sku, GetProductQueryHandler handler, CancellationToken cancellationToken) =>
        {
            ErrorOr<ProductDetails> response = await handler.Handle(new GetProductQuery(sku), cancellationToken);

            return response.ToResult(Results.Ok);
        })
        .WithName("GetProduct")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status404NotFound)
        .AllowAnonymous();
    }
}
