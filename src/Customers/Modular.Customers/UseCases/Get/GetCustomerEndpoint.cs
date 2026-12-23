using Carter;
using ErrorOr;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modular.Authorization;
using Modular.Common;
using Modular.Customers.Authorization;

namespace Modular.Customers.UseCases.Get;

public sealed class GetCustomerEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/customers/{id:guid}", async (Guid id, GetCustomerQueryHandler handler, CancellationToken cancellationToken) =>
        {
            ErrorOr<CustomerDetails> response = await handler.Handle(new GetCustomerQuery(id), cancellationToken);

            return response.ToResult(Results.Ok);
        })
        .WithName("GetCustomer")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status404NotFound)
        .RequireAuthorization(policy => policy.RequirePermission(Permissions.CustomerView));
    }
}
