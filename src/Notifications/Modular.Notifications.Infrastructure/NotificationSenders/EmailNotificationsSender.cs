using ErrorOr;
using Modular.Common;
using Modular.Common.Events;

namespace Modular.Notifications.Infrastructure.NotificationSenders;

internal sealed class EmailNotificationsSender : INotificationSender
{
    public async Task<ErrorOr<Unit>> SendAsync<TNotification>(TNotification notification) where TNotification : IIntegrationEvent
    {
        await Task.Delay(100); // Simulate async operation
        // implement email sending logic here
        return Unit.Value;
    }
}