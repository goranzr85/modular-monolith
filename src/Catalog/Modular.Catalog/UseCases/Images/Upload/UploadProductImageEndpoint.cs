using Carter;
using ErrorOr;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modular.Authorization;
using Modular.Catalog.Authorization;
using Modular.Common;

namespace Modular.Catalog.UseCases.Images.Upload;

public sealed class UploadProductImageEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapPut("/api/products/{sku}/image", async (string sku, HttpRequest request, UploadProductImageCommandHandler handler, CancellationToken cancellationToken) =>
        {
            byte[] content = await ReadAtMostAsync(request.Body, ProductImage.MaxBytes + 1, cancellationToken);

            ErrorOr<Unit> response = await handler.Handle(new UploadProductImageCommand(sku, content), cancellationToken);

            return response.ToResult(_ => Results.NoContent());
        })
        .WithName("UploadProductImage")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status204NoContent)
        .Produces(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status404NotFound)
        .RequireAuthorization(policy => policy.RequirePermission(Permissions.CatalogUpdate));
    }

    private static async Task<byte[]> ReadAtMostAsync(Stream body, int limit, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[limit];
        int length = await body.ReadAtLeastAsync(buffer, limit, throwOnEndOfStream: false, cancellationToken);

        return buffer[..length];
    }
}
