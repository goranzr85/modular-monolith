using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Modular.Common.Events;
using Modular.Customers.IntegrationEvents;
using CustomerContact = Modular.Common.User.Contact;
using CustomerFullName = Modular.Common.User.FullName;

namespace Modular.Notifications.Customers;
internal sealed class CustomerEventsHandler : IIntegrationEventConsumer<CustomerChanged>
{
    private readonly NotificationDbContext _dbContext;
    private readonly ILogger<CustomerEventsHandler> _logger;

    public CustomerEventsHandler(NotificationDbContext dbContext, ILogger<CustomerEventsHandler> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    public async Task ConsumeAsync(CustomerChanged message, CancellationToken cancellationToken)
    {
        Customer? customer = await _dbContext.Customers.FirstOrDefaultAsync(c => c.Id == message.CustomerId, cancellationToken);

        if (customer is null)
        {
            customer = new Customer { Id = message.CustomerId };
            _dbContext.Customers.Add(customer);
        }
        else if (message.Version <= customer.Version)
        {
            _logger.LogInformation("Ignoring version {Version} of customer {CustomerId}; version {CurrentVersion} is stored.",
                message.Version, message.CustomerId, customer.Version);
            return;
        }

        FullName fullName = message.FullName;
        ContactInfo contact = message.Contact;

        customer.FullName = CustomerFullName.Create(fullName.FirstName, fullName.MiddleName, fullName.LastName).Value;
        customer.Contact = new CustomerContact(contact.Email, contact.PhoneNumber, contact.PrimaryContactType);
        customer.Version = message.Version;

        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
