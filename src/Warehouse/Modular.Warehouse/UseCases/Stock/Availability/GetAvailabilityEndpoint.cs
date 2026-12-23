using Carter;
using ErrorOr;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Modular.Common;

namespace Modular.Warehouse.UseCases.Stock.Availability;

public sealed class GetAvailabilityEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/availability", async ([FromQuery(Name = "sku")] string[]? skus, GetAvailabilityQueryHandler handler, CancellationToken cancellationToken) =>
        {
            ErrorOr<List<ProductAvailability>> response = await handler.Handle(new GetAvailabilityQuery(skus ?? []), cancellationToken);

            return response.ToResult(Results.Ok);
        })
        .WithName("GetAvailability")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status400BadRequest)
        .AllowAnonymous();
    }
}
