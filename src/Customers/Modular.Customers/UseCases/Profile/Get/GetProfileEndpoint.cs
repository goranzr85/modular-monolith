using System.Security.Claims;
using Carter;
using ErrorOr;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modular.Authorization;
using Modular.Common;
using Modular.Customers.Authorization;

namespace Modular.Customers.UseCases.Profile.Get;

public sealed class GetProfileEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/my/profile", async (ClaimsPrincipal user, GetProfileQueryHandler handler, CancellationToken cancellationToken) =>
        {
            ErrorOr<ProfileResponse> response = await handler.Handle(new GetProfileQuery(user.GetCustomerId()), cancellationToken);

            return response.ToResult(Results.Ok);
        })
        .WithName("GetProfile")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status404NotFound)
        .RequireAuthorization(policy => policy.RequireCustomer(Permissions.CustomerOwn));
    }
}
