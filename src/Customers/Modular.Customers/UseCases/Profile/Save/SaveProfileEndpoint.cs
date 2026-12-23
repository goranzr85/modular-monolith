using System.Security.Claims;
using Carter;
using ErrorOr;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modular.Authorization;
using Modular.Common;
using Modular.Customers.Authorization;
using Modular.Customers.Models;

namespace Modular.Customers.UseCases.Profile.Save;

internal sealed record SaveProfileRequest(string? FirstName, string? MiddleName, string? LastName, string? Phone, AddressDto? ShippingAddress);

public sealed class SaveProfileEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapPut("/api/my/profile", async (SaveProfileRequest request, ClaimsPrincipal user, SaveProfileCommandHandler handler, CancellationToken cancellationToken) =>
        {
            SaveProfileCommand command = new(user.GetCustomerId(), user.GetEmail(), request.FirstName, request.MiddleName,
                request.LastName, request.Phone, request.ShippingAddress);

            ErrorOr<Unit> response = await handler.Handle(command, cancellationToken);

            return response.ToResult(_ => Results.NoContent());
        })
        .WithName("SaveProfile")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status204NoContent)
        .Produces(StatusCodes.Status400BadRequest)
        .Produces(StatusCodes.Status409Conflict)
        .RequireAuthorization(policy => policy.RequireCustomer(Permissions.CustomerOwn));
    }
}
