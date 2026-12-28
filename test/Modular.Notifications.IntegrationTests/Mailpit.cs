using System.Net.Http.Json;
using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace Modular.Notifications.IntegrationTests;

internal sealed record ReceivedEmail(string From, string To, string Subject, string Text);

internal sealed class Mailpit : IAsyncDisposable
{
    public const string AcceptedDomain = "example.com";

    private readonly IContainer _container = new ContainerBuilder("axllent/mailpit:v1.35.1")
        .WithPortBinding(1025, true)
        .WithPortBinding(8025, true)
        .WithEnvironment("MP_SMTP_ALLOWED_RECIPIENTS", $"@{AcceptedDomain}$")
        .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request.ForPort(8025).ForPath("/readyz")))
        .Build();

    private readonly HttpClient _client = new();

    public string Host => _container.Hostname;

    public int SmtpPort => _container.GetMappedPublicPort(1025);

    public Task StartAsync() => _container.StartAsync();

    public async Task<ReceivedEmail[]> SentToAsync(string address)
    {
        string api = $"http://{_container.Hostname}:{_container.GetMappedPublicPort(8025)}/api/v1";
        JsonElement found = await _client.GetFromJsonAsync<JsonElement>($"{api}/search?query={Uri.EscapeDataString($"to:\"{address}\"")}");
        List<ReceivedEmail> emails = [];

        foreach (JsonElement summary in found.GetProperty("messages").EnumerateArray())
        {
            JsonElement email = await _client.GetFromJsonAsync<JsonElement>($"{api}/message/{summary.GetProperty("ID").GetString()}");
            emails.Add(new ReceivedEmail(
                email.GetProperty("From").GetProperty("Address").GetString()!,
                email.GetProperty("To")[0].GetProperty("Address").GetString()!,
                email.GetProperty("Subject").GetString()!,
                email.GetProperty("Text").GetString()!.ReplaceLineEndings("\n")));
        }

        return [.. emails];
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _container.DisposeAsync();
    }
}
