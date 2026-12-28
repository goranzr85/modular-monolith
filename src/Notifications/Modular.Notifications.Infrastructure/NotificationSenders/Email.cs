namespace Modular.Notifications.Infrastructure.NotificationSenders;

public sealed record Email(string RecipientName, string RecipientAddress, string Subject, string Body);
