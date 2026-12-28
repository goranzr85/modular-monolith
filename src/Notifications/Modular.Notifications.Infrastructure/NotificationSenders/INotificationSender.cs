namespace Modular.Notifications.Infrastructure.NotificationSenders;

public interface INotificationSender
{
    Task SendAsync(Email email, CancellationToken cancellationToken);
}
