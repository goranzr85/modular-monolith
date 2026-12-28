# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

A learning/reference project demonstrating a **modular monolith** architecture in .NET 10 with an Angular 22
client (a public storefront and an operator console): asynchronous inter-module communication via an outbox + RabbitMQ, event sourcing (in the Orders and Warehouse
modules), Aspire for local orchestration, Keycloak-based permissions, and OpenTelemetry. There is no caching
layer. See `README.md` for the feature list and the roadmap (Serilog does not exist
yet, so don't assume it does).

## Commands

- Build: `dotnet build modular-monolith.sln`
- Run the whole system (API + Angular client + Postgres + RabbitMQ + Keycloak + Mailpit via Aspire; needs Docker): `dotnet run --project src/modular-monolith.AppHost`
- Run the API only (needs Postgres/RabbitMQ/Keycloak reachable via the connection strings/config it expects): `dotnet run --project src/Modular.WebApi`
- Run all tests (needs Docker, they use Testcontainers): `dotnet test modular-monolith.sln`
- Run one module's tests: `dotnet test test/Modular.<Module>.IntegrationTests`
- Client (from `client/`): `npm install`, `npm start`, `npm run build`, `npm test -- --watch=false` (Vitest).
- End-to-end tests (from `e2e/`, needs Docker and `npm install` in `client/`): `npm install`, `npx playwright install chromium`, `npm test`. They start the AppHost with `--E2E=true`.
- Local ports come from the committed `Properties/launchSettings.json` files. The API must stay on `https://localhost:7089`, because the client's `environment.development.ts` and the Keycloak realm export depend on it.
- EF Core migrations are per-module (see Persistence below), e.g. from a module's project directory:
  `dotnet ef migrations add <Name> --project src/Catalog/Modular.Catalog --startup-project src/Modular.WebApi`
- Package versions are centrally managed in `Directory.Packages.props` (`ManagePackageVersionsCentrally`) — add a `<PackageVersion>` there, then reference the package (no version) in the `.csproj`.
- Shared build settings (TargetFramework net10.0, Nullable/ImplicitUsings enabled, SonarAnalyzer) live in `Directory.Build.props` and apply to every project automatically.

## Architecture

### Module layout

Each business capability is a top-level folder under `src/` (Catalog, Customers, Orders, Payments,
Warehouse, Notifications), plus `Common` for cross-cutting code. Within a module you'll typically find
some subset of:

- `Modular.<Module>` — the core module: domain models, `UseCases/` (one folder per use case: command,
  handler, Carter endpoint and, where needed, a FluentValidation validator, colocated in the same file or folder),
  `Authorization/Permissions.cs`, `Errors/`, `Migrations/`, and the module's own `DbContext`.
- `Modular.<Module>.Infrastructure` — background jobs (Quartz) and the domain→integration event converter
  for that module. Warehouse doesn't have one; Catalog, Customers, Notifications and Payments do. In Orders it
  holds only the job that checks waiting orders.
- `Modular.<Module>.IntegrationEvents` — the public contracts (`IIntegrationEvent` records) that other
  modules are allowed to reference. This is the only piece of a module another module may depend on.

`Modular.WebApi` is the single deployable host: it references every module's registration extension
(`RegisterCatalogModule`, `RegisterOrderModule`, `AddWarehouse`, `RegisterNotificationsModule`,
`RegisterCustomerModule`, `RegisterPaymentsModule`) and wires them up in `Program.cs`. There is no per-module API process — module
boundaries are enforced by project references and code organization, not by deployment.

`modular-monolith.AppHost` is the Aspire orchestrator (`AppHost.cs`) that spins up Postgres, RabbitMQ, Mailpit and
Keycloak (with a bind-mounted realm export under `keycloak-config/`) and runs `Modular.WebApi` and the
Angular client against them for local dev.

`client/` is the Angular storefront and operator console; read `client/README.md` before changing it.

### Use case pattern

Endpoints are Carter modules (`ICarterModule`) mapped in one file per use case, e.g.
`UseCases/Change/ChangeProductEndpoint.cs`. The handler pattern is consistent:

1. Endpoint maps an HTTP route, builds a command from the request DTO, calls the injected
   `<UseCase>CommandHandler.Handle(...)` directly (no MediatR or other mediator), and converts the `ErrorOr<T>` result to an `IResult` with `.ToResult(...)` (see
   `Modular.Common.ErrorOrExtensions`) — errors map to Problem Details (400/404/409/500 by `ErrorType`).
2. Command + validator + handler usually live together in one file named after the use case (e.g.
   `ChangeProductCommand.cs` contains the validator, the `internal sealed record` command, and the
   handler). Handlers talk directly to the module's `DbContext` (or Marten store), call their validator themselves, and are
   registered in the module's `ServiceRegistration.cs`; a new handler must be added there.
3. Endpoints require permission via `RequireAuthorization(policy => policy.RequirePermission(Permissions.X))`,
   where `Permissions` is a per-module static class of `"module:action"` strings.

List endpoints take `?page=1&pageSize=20&search=` and answer with `PagedResult<T>`
(`Modular.Common.Paging` validates them). Public endpoints say `.AllowAnonymous()` and never return a stock
quantity; shoppers get the label from `GET /api/availability`.

Catalog publishes one `ProductChanged` message with the full current state and a growing `Version`; editing
a product sends the version that was read, and an older one gets 409. Warehouse and Orders keep a copy and
ignore versions that are not newer.

`Seed:Enabled` (default in development, refused in Production) fills empty Catalog and Warehouse modules
(`CatalogSeeder`, `WarehouseSeeder`; the two SKU lists must match).

### Domain events → integration events (outbox pattern)

Catalog, Customers and Payments follow an outbox flow (Notifications has an inbox instead:
`ProcessInboxMessagesJob`):

1. Aggregate roots derive from `Modular.Common.AggregateRoot` and call `RaiseEvent(IDomainEvent)`.
2. `EventsToOutboxMessagesInterceptors` (an EF `SaveChangesInterceptor`, registered per-`DbContext`) runs
   on every `SaveChanges`, pulls pending domain events off tracked aggregates, and serializes them into an
   `OutboxMessages` table (Newtonsoft.Json with `TypeNameHandling.All`, so the type is embedded).
3. A per-module Quartz job (`<Module>.Infrastructure/BackgroundJobs/ProcessOutboxMessagesJob`, registered
   via `Register<Module>sBackgroundJobs(interval)`; the interval is the `Jobs:Interval` setting, 2 seconds by
   default) runs `Modular.Common.Messaging.OutboxProcessor`. It takes pending rows in order of time, converts
   each with the module's `DomainToIntegrationEventConverter` (a `switch` mapping each known domain event type
   to its public integration event), publishes it with the row id as the
   AMQP `MessageId` and publisher confirms (Polly retry pipeline `Constants.ResiliencePipelineName`), and saves
   after every row. A row that can never be published (unreadable, unmapped or not serializable) is marked
   processed with `Error` set and logged; when publishing fails, the batch stops and the row stays pending.
4. Other modules consume integration events by implementing `IIntegrationEventConsumer<TMessage>` and
   registering a `RabbitMqConsumerHostedService<TConsumer>` (`Modular.Common.Messaging`) per consumer class
   via each module's `Add<Module>Consumers(...)` extension, wired up centrally in
   `Modular.WebApi/Program.cs`. The host reflects over every `IIntegrationEventConsumer<T>` the consumer
   implements, binds one durable queue (kebab-case of the consumer's class name) to each message type's
   exchange, and dispatches by the AMQP `type` property; failed deliveries retry in-process (5 attempts with
   pauses of 1, 5, 15 and 30 seconds, `RabbitMqConsumerOptions`) before nacking to a per-queue dead-letter
   exchange. A consumer that needs the message id takes a scoped `MessageContext`. Publishing uses
   `mandatory: false`, so `Program.cs` registers consumers before the Warehouse daemon, and Quartz jobs start
   only after every hosted service has started. There is no message broker framework (MassTransit)
   in this codebase — RabbitMQ.Client is used directly; see `src/Common/Modular.Common/Messaging/`.

A customer's id is the `sub` of their Keycloak account (ADR 0003), and the email comes from the token, so it is
not unique. Only `PUT /api/my/profile` writes customers, as a full replace that raises at most one event.

Customers publishes a single `CustomerChanged` message with the full current state and a growing `Version`;
each of its domain events carries that state (`CustomerState`). Consumers create a missing copy and ignore
versions that are not newer. Notifications keys its inbox by message id.

When adding a new domain event that should cross module boundaries: add the domain event in the core
project, add a separate public integration event record in `Modular.<Module>.IntegrationEvents` (no type
may be both), and add a case to that module's
`DomainToIntegrationEventConverter` — the outbox job throws `InvalidOperationException` for unmapped event
types, so a missed case is a runtime failure, not a compile error.

### Orders and Warehouse use Marten

Both are event sourced and have no EF Core. Each has its own named store and schema (`IOrderStore`, `Orders`, Guid
streams; `IWarehouseStore`, `Warehouse`, string streams). There is no default store, so never inject `IDocumentStore`.
`AddOrderStore` and `AddWarehouseConsumers` configure them, and `Program.cs` applies both schemas at startup, because
creating them on the first request collides with the daemon and times out.

Each module publishes from an `IntegrationEventPublisher` subscribed to its store instead of the outbox. The async
daemon runs in `HotCold` mode, events store the correlation id that links the publish span to the request, the Marten
event id is the message id, and the subscription retries until the broker accepts. A new event must be mapped there or
listed as unpublished, otherwise it is recorded as failed (`UnpublishedEvent`).

Both stores set `UseMonitoredAdvisoryLock = false`. The monitor of one store keeps a transaction open, and the daemon of the
other then waits for it forever once a rolled back append leaves a gap in the event sequence, so nothing is published.

### Orders

One stream per order: `OrderPlaced`, `OrderStockReserved`, `OrderPaid`, `OrderShipped`, `OrderCanceled`. Methods of
`Order` decide and return an event or an error; only `Apply` changes state. Append through `OrderTransaction`, which
computes `Order` from the stream and decides again after a collision, so the first recorded change wins and the other
gets 409. `OrderView` is the inline document for the screens; do not decide on it. An operator ships a paid order with `POST /api/orders/{id}/ship`. The list sorts paid
orders oldest first and all others newest first.

`POST /api/my/orders` takes the order id from the client: the same id from the same customer returns the existing order
(200), and changed prices give 409 with `prices` in the Problem Details. `CheckWaitingOrdersJob` runs every minute,
expires unpaid orders 30 minutes after their stock was reserved, and reports orders that stay in `Placed` for more than
5 minutes (`orders.stuck_in_placed`). An outdated answer from Warehouse or Payments is ignored; one about an unknown order throws.

In the client, `PendingOrderService` holds the order id from checkout until the outcome is known, and only `settle` takes
ordered quantities out of the cart, once the stock was reserved. Read a shopper's order through `MyOrdersService.get`,
which calls it. `OrderPaymentComponent` offers to pay only while the payment, not the order, says `AwaitingPayment`.

### Tracing an order

Every span and log entry about an order carries `order.id`, through `OrderTracing` (`Modular.Common`). A message about an
order implements `IOrderMessage`, and the publisher and the consumer host then tag it by themselves. An endpoint with an
order id in its route calls `.TraceOrder("<route parameter>")`, and a job wraps its work on one order in
`OrderTracing.Start`. `OrderIdProcessor` (ServiceDefaults) copies the tag to child spans such as database calls.

### Reservations

`ReserveStock` reserves a whole order or nothing. One transaction writes to two kinds of streams: the order's own
(key = order id; `ReservationMade`, `ReservationRejected` or `ReservationClosed`, which is how repeated and late
messages are recognized) and each product's (key = SKU; `ProductReserved`, `ProductReservationReleased`), so orders
competing for the same product collide and `StockTransaction` decides again. `OrderCanceledIntegrationEvent` releases it,
and `OrderShippedIntegrationEvent` lowers on hand as well (`ReservedProductShipped`). Both close the reservation, so a
repeated message changes nothing; a shipment without an active reservation throws.
Decide on `stream.Aggregate` from `FetchForWriting`, not on a document loaded earlier, and never change it before
appending.

### Payments

One `Payment` per order, in EF Core. `RequestPayment` creates it, `client-secret` starts it at the gateway, and only a
`GatewayResult` passed to `GatewayResultRecorder` changes what was paid or refunded. With the fake gateway `/fake-result`
and `ReportFakeRefundsJob` use the recorder, with Stripe the signed webhook does; never set the status elsewhere.

Consumers never call the gateway. They set `NextCall` (cancel or refund), and `CallGatewayJob` makes the call and repeats
it with pauses from 2 seconds to 5 minutes. A cancellation for an unknown order is stored as a canceled payment, so a
later `RequestPayment` is ignored. A payment that succeeds after the cancellation is refunded and not announced.
`Completed` can become `Failed`, never the other way.

Change a payment through `PaymentTransaction`, which reloads and decides again after a collision (`xmin` is the
concurrency token). A completed refund raises `PaymentRefundedEvent`; a failed one is not announced.
`Payments:Gateway` is `Fake` (default, refused in Production) or `Stripe`, which needs `Stripe:SecretKey`, `PublishableKey`
and `WebhookSecret`. Only the services and routes of the chosen gateway are registered. `POST /api/payments/webhook` is anonymous;
the signature is its authentication. It reads only ids and statuses, so an event of another API version is accepted.
`GET /api/my/payments/{id}` returns `stripePublishableKey`, which tells the client which form to show.

The order id is the idempotency key of the PaymentIntent. A refund has none, because Stripe also replays stored errors;
a repeated refund is refused as `charge_already_refunded` and the known one is looked up. Tests replace `IStripeClient`
and never call Stripe. `docs/stripe.md` has the local setup and the checklist by hand.

### Emails

Notifications stores `OrderPaid`, `OrderShipped`, `OrderCanceled` and `PaymentRefunded` in its inbox (`Inbox`, keyed by message id),
one consumer class per message. `ProcessInboxMessagesJob` sends one email per row with `EmailNotificationsSender` (MailKit) and saves
after each. An unknown customer or an SMTP error postpones the row (`NextAttemptAt`, pauses from 2 seconds to 5 minutes); after
24 hours, or at once when no email can be made from it, the row gets `ProcessedAt` and `Error` and an error is logged. A new email needs a
consumer and a case in both switches of `EmailComposer`.

Settings are under `Email` (`Host`, `Port`, `From`, `ShopUrl`). Mailpit listens on 1026 (SMTP) and 8026 (web), not on its
usual ports, and the e2e tests read emails from `http://localhost:8026`.

### Testing

`test/` has one xUnit integration test project per module. They call handlers and consumers directly against
real Postgres/RabbitMQ containers. `test/Modular.WebApi.IntegrationTests` starts the whole host over HTTP
with a test sign-in (`X-Test-Permissions`, `X-Test-Subject` and `X-Test-Email` headers; `ShopFactory.CreateShopper`)
instead of Keycloak.
`test/Modular.ArchitectureTests` needs
no Docker and enforces the module rules of `docs/spec.md` section 2 (project references, type
dependencies, use case namespaces, endpoint permissions, internal handlers, schemas). A new module project
must be reachable through its references, and new rules get no exceptions. `.github/workflows/pr-build-test.yml`
builds and tests every pull request to `main`, builds and tests the client and runs the Playwright tests in `e2e/`.

### Authorization

The realm export holds the users `operator` and `shopper` (password equals the username) and the realm roles of the same names, which group the client roles. Keycloak has no data volume, so the export is the only lasting source of the realm.

Keycloak issues JWTs; `KeycloakRolesClaimsTransformation` (`Modular.Authorization`) reads the
`resource_access` claim for the `eshop-public` client and maps its `roles` into
`CustomClaimTypes.Permission` claims. `PermissionExtensions.RequirePermission(...)` builds the
authorization policy each endpoint uses. Permission strings are defined per-module in
`Authorization/Permissions.cs` as `"<module>:<action>"` (e.g. `catalog:update`).

Shopper routes live under `/api/my` and use `policy.RequireCustomer(Permissions.X)`, which also needs a `sub` that
is a GUID (403 otherwise). Handlers get the id from `User.GetCustomerId()`, never from the request.

### Database

All modules share one Postgres database (`eshop`, provisioned by Aspire) but use separate schemas and a
per-schema `__EFMigrationsHistory` table (set via `MigrationsHistoryTable(..., <Module>DbContext.Schema)`
in each module's `AddDbContext` call). Migrations for every module's `DbContext` are applied at startup in
`Modular.WebApi/Program.cs` (`Database.MigrateAsync()` per context, then the two Marten stores) — there's no separate
migration step in deployment.
