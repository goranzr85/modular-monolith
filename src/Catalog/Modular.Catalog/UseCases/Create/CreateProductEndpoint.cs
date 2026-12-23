using Carter;
using ErrorOr;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modular.Authorization;
using Modular.Catalog.Authorization;
using Modular.Common;

namespace Modular.Catalog.UseCases.Create;
public sealed class CreateProductEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/products", async (CreateProductRequest request, CreateProductCommandHandler handler, CancellationToken cancellationToken) =>
        {
            CreateProductCommand command = new(request.Sku, request.Name, request.Description, request.Price);

            ErrorOr<Unit> response = await handler.Handle(command, cancellationToken);

            return response.ToResult(_ => Results.Created($"/api/products/{command.Sku}", command.Sku));
        })
        .WithName("CreateProduct")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status500InternalServerError)
        .Produces(StatusCodes.Status201Created)
        .Produces(StatusCodes.Status409Conflict)
        .RequireAuthorization(policy => policy.RequirePermission(Permissions.CatalogCreate));
    }
}
