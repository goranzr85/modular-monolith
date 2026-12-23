using Carter;
using ErrorOr;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modular.Authorization;
using Modular.Common;
using Modular.Customers.Authorization;

namespace Modular.Customers.UseCases.List;

public sealed class ListCustomersEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/customers", async (int? page, int? pageSize, string? search, ListCustomersQueryHandler handler, CancellationToken cancellationToken) =>
        {
            ErrorOr<PagedResult<CustomerListItem>> response = await handler.Handle(new ListCustomersQuery(page, pageSize, search), cancellationToken);

            return response.ToResult(Results.Ok);
        })
        .WithName("ListCustomers")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status400BadRequest)
        .RequireAuthorization(policy => policy.RequirePermission(Permissions.CustomerView));
    }
}
