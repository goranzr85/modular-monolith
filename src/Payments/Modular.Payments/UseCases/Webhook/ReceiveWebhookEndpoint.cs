using Carter;
using ErrorOr;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Modular.Common;
using Modular.Payments.Gateway;

namespace Modular.Payments.UseCases.Webhook;

public sealed class ReceiveWebhookEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        if (app.ServiceProvider.GetService<StripeSettings>() is null)
        {
            return;
        }

        app.MapPost("/api/payments/webhook", async (HttpRequest request, ReceiveWebhookCommandHandler handler, CancellationToken cancellationToken) =>
        {
            using StreamReader reader = new(request.Body);
            string payload = await reader.ReadToEndAsync(cancellationToken);
            ErrorOr<Unit> response = await handler.Handle(new ReceiveWebhookCommand(payload, request.Headers["Stripe-Signature"]), cancellationToken);

            return response.ToResult(_ => Results.Ok());
        })
        .WithName("ReceiveStripeWebhook")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status400BadRequest)
        .AllowAnonymous();
    }
}
