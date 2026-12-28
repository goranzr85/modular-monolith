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

namespace Modular.Payments.UseCases.Get;

public sealed class GetMyPaymentEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        string? publishableKey = app.ServiceProvider.GetService<StripeSettings>()?.PublishableKey;

        app.MapGet("/api/my/payments/{orderId:guid}", async (Guid orderId, ClaimsPrincipal user, GetPaymentQueryHandler handler, CancellationToken cancellationToken) =>
        {
            ErrorOr<PaymentDetails> response = await handler.Handle(new GetPaymentQuery(orderId, user.GetCustomerId()), cancellationToken);

            return response.ToResult(payment => Results.Ok(payment with { StripePublishableKey = publishableKey }));
        })
        .WithName("GetMyPayment")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status404NotFound)
        .TraceOrder("orderId")
        .RequireAuthorization(policy => policy.RequireCustomer(Permissions.PaymentOwn));
    }
}
