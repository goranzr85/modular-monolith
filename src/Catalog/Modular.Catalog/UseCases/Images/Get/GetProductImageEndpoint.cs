using Carter;
using ErrorOr;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modular.Common;

namespace Modular.Catalog.UseCases.Images.Get;

public sealed class GetProductImageEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/products/{sku}/image", async (string sku, string? v, HttpContext context, GetProductImageQueryHandler handler, CancellationToken cancellationToken) =>
        {
            ErrorOr<ProductImage> response = await handler.Handle(new GetProductImageQuery(sku), cancellationToken);

            return response.ToResult(image =>
            {
                context.Response.Headers.XContentTypeOptions = "nosniff";
                context.Response.Headers.CacheControl = v == image.Hash ? "public, max-age=31536000, immutable" : "no-cache";

                return Results.Bytes(image.Content, image.ContentType);
            });
        })
        .WithName("GetProductImage")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status404NotFound)
        .AllowAnonymous();
    }
}
