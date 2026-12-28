using Carter;
using ErrorOr;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modular.Authorization;
using Modular.Common;
using Modular.Payments.Authorization;

namespace Modular.Payments.UseCases.Get;

public sealed class GetPaymentEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/payments/{orderId:guid}", async (Guid orderId, GetPaymentQueryHandler handler, CancellationToken cancellationToken) =>
        {
            ErrorOr<PaymentDetails> response = await handler.Handle(new GetPaymentQuery(orderId), cancellationToken);

            return response.ToResult(Results.Ok);
        })
        .WithName("GetPayment")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status404NotFound)
        .TraceOrder("orderId")
        .RequireAuthorization(policy => policy.RequirePermission(Permissions.PaymentView));
    }
}
