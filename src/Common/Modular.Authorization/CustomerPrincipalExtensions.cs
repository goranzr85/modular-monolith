using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace Modular.Authorization;

public static class CustomerPrincipalExtensions
{
    // For routes under /api/my: the permission, and a token whose subject can be a customer id. Without either the answer is 403.
    public static void RequireCustomer(this AuthorizationPolicyBuilder builder, string permission)
    {
        builder.RequirePermission(permission);
        builder.AddRequirements(new CustomerIdRequirement());
    }

    public static Guid GetCustomerId(this ClaimsPrincipal user) => user.TryGetCustomerId()
        ?? throw new InvalidOperationException("The token has no customer id. Does the endpoint use RequireCustomer?");

    public static string? GetEmail(this ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.Email) ?? user.FindFirstValue("email");

    internal static Guid? TryGetCustomerId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub"), out Guid id) && id != Guid.Empty
            ? id
            : null;
}

public sealed class CustomerIdRequirement : AuthorizationHandler<CustomerIdRequirement>, IAuthorizationRequirement
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, CustomerIdRequirement requirement)
    {
        if (context.User.TryGetCustomerId() is not null)
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
