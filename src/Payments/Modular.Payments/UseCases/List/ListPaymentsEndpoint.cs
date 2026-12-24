using Carter;
using ErrorOr;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Modular.Authorization;
using Modular.Common;
using Modular.Payments.Authorization;
using Modular.Payments.Models;

namespace Modular.Payments.UseCases.List;

public sealed class ListPaymentsEndpoint : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/payments", async (int? page, int? pageSize, RefundStatus? refundStatus, ListPaymentsQueryHandler handler, CancellationToken cancellationToken) =>
        {
            ErrorOr<PagedResult<PaymentListItem>> response =
                await handler.Handle(new ListPaymentsQuery(page, pageSize, refundStatus), cancellationToken);

            return response.ToResult(Results.Ok);
        })
        .WithName("ListPayments")
        .WithTags(Constants.EndpointTag)
        .Produces(StatusCodes.Status200OK)
        .Produces(StatusCodes.Status400BadRequest)
        .RequireAuthorization(policy => policy.RequirePermission(Permissions.PaymentView));
    }
}
