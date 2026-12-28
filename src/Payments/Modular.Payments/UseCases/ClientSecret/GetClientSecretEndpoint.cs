using System.Security.Claims;
using Carter;
using ErrorOr;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modular.Authorization;
using Modular.Common;
using Modular.Payments.Authorization;

namespace Modular.Payments.UseCases.ClientSecret;

internal sealed record ClientSecretResponse(string ClientSecret);

public sealed class GetClientSecretEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/my/payments/{orderId:guid}/client-secret", async (Guid orderId, ClaimsPrincipal user, GetClientSecretCommandHandler handler, CancellationToken cancellationToken) =>
        {
            ErrorOr<string> response = await handler.Handle(new GetClientSecretCommand(orderId, user.GetCustomerId()), cancellationToken);

            return response.ToResult(clientSecret => Results.Ok(new ClientSecretResponse(clientSecret)));
        })
        .WithName("GetClientSecret")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status404NotFound)
        .Produces(StatusCodes.Status409Conflict)
        .TraceOrder("orderId")
        .RequireAuthorization(policy => policy.RequireCustomer(Permissions.PaymentOwn));
    }
}
