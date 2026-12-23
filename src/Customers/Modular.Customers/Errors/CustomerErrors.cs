using ErrorOr;

namespace Modular.Customers.Errors;

internal static class CustomerErrors
{
    internal static Error CustomerNotFound(Guid customerId) =>
        Error.NotFound("Customer.NotFound", $"Customer with ID '{customerId}' was not found.");

    internal static Error ProfileNotFound() =>
        Error.NotFound("Customer.ProfileNotFound", "You have not saved your details yet.");

    internal static Error ConcurrentModification() =>
        Error.Conflict("Customer.ConcurrentModification", "Your details are being changed somewhere else. Please try again.");
}
