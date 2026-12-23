using ErrorOr;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Modular.Common;
using Modular.Common.User;
using Modular.Common.User.Configuration;
using Modular.Customers.Errors;
using Modular.Customers.Models;
using Npgsql;

namespace Modular.Customers.UseCases.Profile.Save;

internal sealed class SaveProfileCommandValidator : AbstractValidator<SaveProfileCommand>
{
    public SaveProfileCommandValidator()
    {
        RuleFor(o => o.FirstName).NotEmpty().MaximumLength(FullNameConfiguration.FirstNameLength);
        RuleFor(o => o.MiddleName).MaximumLength(FullNameConfiguration.MiddleNameLength);
        RuleFor(o => o.LastName).NotEmpty().MaximumLength(FullNameConfiguration.LastNameLength);
        RuleFor(o => o.Phone).MaximumLength(ContactConfiguration.PhoneMaxLength);

        RuleFor(o => o.Email)
            .NotEmpty().WithMessage("Your account has no email address.")
            .MaximumLength(ContactConfiguration.EmailMaxLength);

        RuleFor(o => o.ShippingAddress).NotNull().ChildRules(address =>
        {
            address.RuleFor(a => a!.Street).NotEmpty().MaximumLength(AddressConfiguration.StreetMaxLength);
            address.RuleFor(a => a!.City).NotEmpty().MaximumLength(AddressConfiguration.CityMaxLength);
            address.RuleFor(a => a!.State).NotEmpty().MaximumLength(AddressConfiguration.StateMaxLength);
            address.RuleFor(a => a!.Zip).NotEmpty().MaximumLength(AddressConfiguration.ZipMaxLength);
        });
    }
}

internal sealed record SaveProfileCommand(Guid CustomerId, string? Email, string? FirstName, string? MiddleName, string? LastName,
    string? Phone, AddressDto? ShippingAddress);

internal sealed class SaveProfileCommandHandler
{
    private const int MaxAttempts = 5;

    private readonly CustomerDbContext _customerDbContext;
    private readonly IValidator<SaveProfileCommand> _validator;

    public SaveProfileCommandHandler(CustomerDbContext customerDbContext, IValidator<SaveProfileCommand> validator)
    {
        _customerDbContext = customerDbContext;
        _validator = validator;
    }

    public async Task<ErrorOr<Unit>> Handle(SaveProfileCommand request, CancellationToken cancellationToken)
    {
        List<Error> validationErrors = await _validator.GetValidationErrorsAsync(request, cancellationToken);

        if (validationErrors.Count > 0)
        {
            return validationErrors;
        }

        AddressDto shippingAddress = request.ShippingAddress!;
        ErrorOr<FullName> fullName = FullName.Create(request.FirstName!, NullIfBlank(request.MiddleName), request.LastName!);
        ErrorOr<Address> address = Address.Create(shippingAddress.Street, shippingAddress.City, shippingAddress.State, shippingAddress.Zip);

        if (fullName.IsError)
        {
            return fullName.Errors;
        }

        if (address.IsError)
        {
            return address.Errors;
        }

        for (int attempt = 0; attempt < MaxAttempts; attempt++)
        {
            if (await TrySaveAsync(request, fullName.Value, address.Value, cancellationToken))
            {
                return Unit.Value;
            }

            _customerDbContext.ChangeTracker.Clear();
        }

        return CustomerErrors.ConcurrentModification();
    }

    // False when a parallel request created or changed the customer first; the next attempt then starts from its result.
    private async Task<bool> TrySaveAsync(SaveProfileCommand request, FullName fullName, Address address, CancellationToken cancellationToken)
    {
        string email = request.Email!;
        string? phone = NullIfBlank(request.Phone);

        Customer? customer = await _customerDbContext.Customers
            .FirstOrDefaultAsync(c => c.Id == request.CustomerId, cancellationToken);

        if (customer is null)
        {
            _customerDbContext.Customers.Add(Customer.Create(request.CustomerId, fullName, address, email, phone));
        }
        else
        {
            customer.Change(fullName, address, email, phone);
        }

        try
        {
            await _customerDbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return false;
        }
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
