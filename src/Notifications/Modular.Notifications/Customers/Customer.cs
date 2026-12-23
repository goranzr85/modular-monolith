using Modular.Common.User;

namespace Modular.Notifications.Customers;
public sealed class Customer
{
    public Guid Id { get; init; }
    public FullName FullName { get; internal set; }
    public string Email { get; internal set; }
    public string? Phone { get; internal set; }
    public long Version { get; internal set; }
}
