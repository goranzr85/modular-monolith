using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Modular.Notifications.Infrastructure.NotificationSenders;

internal sealed class EmailNotificationsSender : INotificationSender
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private readonly EmailSettings _settings;

    public EmailNotificationsSender(IOptions<EmailSettings> settings)
    {
        _settings = settings.Value;
    }

    public async Task SendAsync(Email email, CancellationToken cancellationToken)
    {
        using MimeMessage message = new();
        message.From.Add(new MailboxAddress("E-Shop", _settings.From));
        message.To.Add(new MailboxAddress(email.RecipientName, email.RecipientAddress));
        message.Subject = email.Subject;
        message.Body = new TextPart("plain") { Text = email.Body };

        using SmtpClient client = new() { Timeout = (int)Timeout.TotalMilliseconds };
        await client.ConnectAsync(_settings.Host, _settings.Port, SecureSocketOptions.Auto, cancellationToken);
        await client.SendAsync(new SendRequest(message), cancellationToken);
        await client.DisconnectAsync(true, cancellationToken);
    }
}
