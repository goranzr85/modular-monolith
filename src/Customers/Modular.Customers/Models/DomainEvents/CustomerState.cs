using Modular.Common.User;

namespace Modular.Customers.Models.DomainEvents;

public sealed record CustomerState(Guid Id, long Version, string FirstName, string? MiddleName, string LastName,
    string Street, string City, string State, string Zip,
    string ShippingStreet, string ShippingCity, string ShippingState, string ShippingZip,
    string? Email, string? PhoneNumber, PrimaryContactType PrimaryContactType);
