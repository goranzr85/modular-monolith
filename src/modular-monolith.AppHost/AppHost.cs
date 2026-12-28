var builder = DistributedApplication.CreateBuilder(args);

bool isE2E = builder.Configuration["E2E"] == "true";

var keycloak = builder.AddKeycloak("keycloak", 8080)
    .WithRealmImport("./keycloak-config")
    .WithExternalHttpEndpoints();

var username = builder.AddParameter(
    name: "postgres-username",
    value: builder.Configuration["postgres-username"]!,
    secret: true);

var password = builder.AddParameter(
    name: "postgres-password",
    value: builder.Configuration["postgres-password"]!,
    secret: true);

var postgres = builder
    .AddPostgres("postgres-db", username, password);

var postgresDb = postgres.AddDatabase("eshop");

var rabbitMqUsername = builder.AddParameter(
    name: "rabbitmq-username",
    value: builder.Configuration["rabbitmq-username"]!,
    secret: true);

var rabbitMqPassword = builder.AddParameter(
    name: "rabbitmq-password",
    value: builder.Configuration["rabbitmq-password"]!,
    secret: true);

var rabbitmq = builder.AddRabbitMQ("rabbitmq", rabbitMqUsername, rabbitMqPassword)
    .WithManagementPlugin();

var mailpit = builder.AddContainer("mailpit", "axllent/mailpit", "v1.35.1")
    .WithEndpoint(port: 1026, targetPort: 1025, name: "smtp")
    .WithHttpEndpoint(port: 8026, targetPort: 8025, name: "http")
    .WithExternalHttpEndpoints();

var smtp = mailpit.GetEndpoint("smtp");

var webapi = builder.AddProject<Projects.Modular_WebApi>("modular-webapi")
    .WithReference(postgresDb)
    .WaitFor(postgresDb)
    .WithReference(rabbitmq)
    .WaitFor(rabbitmq)
    .WithReference(keycloak)
    .WaitFor(keycloak)
    .WithEnvironment("Email__Host", smtp.Property(EndpointProperty.Host))
    .WithEnvironment("Email__Port", smtp.Property(EndpointProperty.Port));

if (!isE2E && builder.Configuration["Payments:Gateway"] == "Stripe")
{
    webapi.WithEnvironment("Payments__Gateway", "Stripe")
        .WithEnvironment("Stripe__SecretKey", StripeParameter("stripe-secret-key"))
        .WithEnvironment("Stripe__PublishableKey", StripeParameter("stripe-publishable-key"))
        .WithEnvironment("Stripe__WebhookSecret", StripeParameter("stripe-webhook-secret"));
}

if (isE2E)
{
    webapi.WithHttpHealthCheck("/health", endpointName: "https")
        .WithEnvironment("Jobs__Interval", "00:00:00.500");
}
else
{
    keycloak.WithLifetime(ContainerLifetime.Persistent);

    postgres
        .WithDataVolume()
        .WithPgAdmin(c => c.WithLifetime(ContainerLifetime.Persistent))
        .WithLifetime(ContainerLifetime.Persistent);

    rabbitmq
        .WithDataVolume()
        .WithLifetime(ContainerLifetime.Persistent);

    mailpit.WithLifetime(ContainerLifetime.Persistent);
}

builder.AddJavaScriptApp("eshop-client", "../../client")
    .WithRunScript("start")
    .WithHttpEndpoint(port: 4200, env: "PORT")
    .WithReference(webapi)
    .WaitFor(webapi)
    .WithExternalHttpEndpoints();

await builder.Build().RunAsync();

IResourceBuilder<ParameterResource> StripeParameter(string name) => builder.AddParameter(
    name,
    value: builder.Configuration[name] is { Length: > 0 } value
        ? value
        : throw new InvalidOperationException($"Payments:Gateway is 'Stripe', but '{name}' is not set. See docs/stripe.md."),
    secret: true);
