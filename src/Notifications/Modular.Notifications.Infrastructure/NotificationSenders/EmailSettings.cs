using System.ComponentModel.DataAnnotations;

namespace Modular.Notifications.Infrastructure.NotificationSenders;

internal sealed class EmailSettings
{
    public const string Section = "Email";

    [Required]
    public string Host { get; set; } = string.Empty;

    [Range(1, 65535)]
    public int Port { get; set; }

    [Required]
    public string From { get; set; } = string.Empty;

    [Required, Url]
    public string ShopUrl { get; set; } = string.Empty;
}
