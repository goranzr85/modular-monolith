using Carter;
using ErrorOr;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modular.Authorization;
using Modular.Catalog.Authorization;
using Modular.Common;

namespace Modular.Catalog.UseCases.Change;
public sealed class ChangeProductEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapPut("/api/products/{sku}", async (string sku, ChangeProductRequest request, ChangeProductCommandHandler handler, CancellationToken cancellationToken) =>
        {
            ChangeProductCommand command = new(sku, request.Name, request.Description, request.Price, request.Version);

            ErrorOr<Unit> response = await handler.Handle(command, cancellationToken);

            return response.ToResult(_ => Results.Ok());
        })
       .WithName("ChangeProduct")
       .WithTags(Constants.EndpointTag)
       .Produces(StatusCodes.Status400BadRequest)
       .Produces(StatusCodes.Status500InternalServerError)
       .Produces(StatusCodes.Status200OK)
       .Produces(StatusCodes.Status404NotFound)
       .Produces(StatusCodes.Status409Conflict)
       .RequireAuthorization(policy => policy.RequirePermission(Permissions.CatalogUpdate));
    }
}
