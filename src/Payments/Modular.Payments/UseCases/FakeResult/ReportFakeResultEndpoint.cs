using System.Security.Claims;
using Carter;
using ErrorOr;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Modular.Authorization;
using Modular.Common;
using Modular.Payments.Authorization;
using Modular.Payments.Gateway;

namespace Modular.Payments.UseCases.FakeResult;

internal sealed record FakeResultRequest(bool Succeeded);

public sealed class ReportFakeResultEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        if (app.ServiceProvider.GetService<FakePaymentGateway>() is null)
        {
            return;
        }

        app.MapPost("/api/my/payments/{orderId:guid}/fake-result", async (Guid orderId, FakeResultRequest request, ClaimsPrincipal user, ReportFakeResultCommandHandler handler, CancellationToken cancellationToken) =>
        {
            ErrorOr<Unit> response = await handler.Handle(new ReportFakeResultCommand(orderId, user.GetCustomerId(), request.Succeeded), cancellationToken);

            return response.ToResult(_ => Results.NoContent());
        })
        .WithName("ReportFakeResult")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status204NoContent)
        .Produces(StatusCodes.Status404NotFound)
        .Produces(StatusCodes.Status409Conflict)
        .TraceOrder("orderId")
        .RequireAuthorization(policy => policy.RequireCustomer(Permissions.PaymentOwn));
    }
}
