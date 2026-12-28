using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Modular.Authorization;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using Xunit;

namespace Modular.WebApi.IntegrationTests;

public sealed class ShopFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string PermissionsHeader = "X-Test-Permissions";
    private const string SubjectHeader = "X-Test-Subject";
    private const string EmailHeader = "X-Test-Email";

    private static readonly ILoggerFactory SharedLoggerFactory = LoggerFactory.Create(logging => logging.AddConsole());

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:16-alpine")
        .WithDatabase("eshop")
        .Build();

    private readonly RabbitMqContainer _rabbit = new RabbitMqBuilder("rabbitmq:4-management-alpine")
        .Build();

    public async Task InitializeAsync() => await Task.WhenAll(_postgres.StartAsync(), _rabbit.StartAsync());

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        await _rabbit.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    public HttpClient CreateShopClient(params string[] permissions)
    {
        HttpClient client = CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        if (permissions.Length > 0)
        {
            client.DefaultRequestHeaders.Add(PermissionsHeader, string.Join(' ', permissions));
        }

        return client;
    }

    public HttpClient CreateShopper(string? subject, string? email = "shopper@example.test")
    {
        HttpClient client = CreateShopClient("customer:own", "order:place", "order:own", "payment:own");

        if (subject is not null)
        {
            client.DefaultRequestHeaders.Add(SubjectHeader, subject);
        }

        if (email is not null)
        {
            client.DefaultRequestHeaders.Add(EmailHeader, email);
        }

        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:eshop", _postgres.GetConnectionString());
        builder.UseSetting("ConnectionStrings:rabbitmq", _rabbit.GetConnectionString());
        builder.UseSetting("Jobs:Interval", "00:00:00.500");
        builder.UseSetting("Seed:Enabled", "true");

        builder.ConfigureTestServices(services => services
            .AddSingleton(SharedLoggerFactory)
            .AddAuthentication("Test")
            .AddScheme<AuthenticationSchemeOptions, TestSignIn>("Test", _ => { }));
    }

    private sealed class TestSignIn : AuthenticationHandler<AuthenticationSchemeOptions>
    {
        public TestSignIn(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
            : base(options, logger, encoder)
        {
        }

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            string? permissions = Request.Headers[PermissionsHeader];

            if (permissions is null)
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            ClaimsIdentity identity = new(permissions.Split(' ').Select(p => new Claim(CustomClaimTypes.Permission, p)), Scheme.Name);

            AddClaim(identity, ClaimTypes.NameIdentifier, SubjectHeader);
            AddClaim(identity, ClaimTypes.Email, EmailHeader);

            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }

        private void AddClaim(ClaimsIdentity identity, string type, string header)
        {
            string? value = Request.Headers[header];

            if (value is not null)
            {
                identity.AddClaim(new Claim(type, value));
            }
        }
    }
}
