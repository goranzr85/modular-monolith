# Modular Monolith & Event-Driven Backend (.NET + Angular)

A reference project showing how to build a **modular monolith** in .NET: clear domain boundaries, reliable asynchronous messaging between modules and an Angular client, without the operational overhead of premature microservices.

## Architecture Overview

```mermaid
flowchart LR
    Client[Angular Client] -->|OIDC login| Keycloak[Keycloak]
    Client -->|REST + JWT| API[ASP.NET Core Host]

    subgraph Modular Monolith
        API --> ModA[Module A]
        ModA -->|Transactional write| DB[(PostgreSQL + Outbox)]
        DB -->|Background relay| Bus[RabbitMQ]
        Bus --> ModB[Module B]
    end
```

**Modules:** Catalog, Customers, Orders, Payments, Warehouse and Notifications. All run in a single host (`Modular.WebApi`). They share one PostgreSQL database.

## Key Architectural Highlights

* **Outbox pattern:** domain state and events are saved in the same database transaction, then published to RabbitMQ by a background job, in order and with publisher confirms. Every message has a stable id, a failed consumer retries with pauses before the message is dead-lettered, and an unavailable broker loses nothing.
* **Event sourcing:** the Orders and Warehouse modules store orders, stock changes and reservations as event streams with **Marten**, each in its own store, and publish them from a Marten subscription.
* **Storefront and console:** one Angular app, with a public storefront at `/` (products with images and stock labels and a cart, no sign-in; registration, checkout and the shopper's orders) and the operator console under `/console`.
* **Module isolation:** modules communicate asynchronously through public integration events.
* **CQRS without a mediator library:** each use case has its own command and handler, injected directly into the endpoint.
* **Security:** **Keycloak** authentication with permission-based authorization on the endpoints.
* **Payments:** one payment per order, by card through **Stripe** in test mode or through a fake gateway, which is the default and needs no account. Only a signed webhook marks a payment as paid. Canceling a paid order refunds it in full; a background job calls the gateway and repeats the call until it succeeds.
* **Emails:** the customer gets a plain text email when an order is paid, shipped or canceled and when money is returned. Messages wait in an inbox, and sending is repeated for 24 hours. Locally **Mailpit** catches every email.
* **Observability:** **OpenTelemetry** tracing and metrics, with trace context propagated across the outbox and message broker. Every span and log entry about an order carries `order.id`.
* **Local orchestration:** **.NET Aspire** starts the API, client, PostgreSQL, RabbitMQ, Keycloak and Mailpit together.

## Tech Stack

* **Backend:** .NET 10, ASP.NET Core, Carter, EF Core, Marten, FluentValidation, ErrorOr, Quartz, MailKit, Stripe.net
* **Frontend:** Angular 22, Tailwind CSS, Stripe.js (see [`client/README.md`](client/README.md))
* **Data & Messaging:** PostgreSQL, RabbitMQ
* **Identity:** Keycloak (OIDC)
* **Testing:** xUnit, Testcontainers, Vitest, Playwright
* **Tooling:** .NET Aspire, GitHub Actions, Central Package Management (`Directory.Packages.props`)

## Getting Started

**Prerequisites:** .NET 10 SDK (see `global.json`), Node.js with npm, and Docker running.

1. **Clone the repository:**
   ```bash
   git clone https://github.com/goranzr85/modular-monolith.git
   cd modular-monolith
   ```
2. **Install the client dependencies:**
   ```bash
   npm install --prefix client
   ```
3. **Run everything with .NET Aspire:**
   ```bash
   dotnet run --project src/modular-monolith.AppHost
   ```
The client runs on port 4200. Database migrations and the Marten schemas are applied when the API starts.

The client and the API use HTTPS, so trust the .NET development certificate once: `dotnet dev-certs https --trust`.

### Signing in

The Keycloak realm is imported from the repository with two local development users:

| User | Password | Can use |
|---|---|---|
| `operator` | `operator` | The operator console |
| `shopper` | `shopper` | Checkout and their own orders in the storefront, no operator area |

Browsing the storefront and filling the cart need no account. A new shopper registers on the sign-in page and gets the same rights as `shopper`. Orders can be placed, paid with the fake gateway ("Pay" or "Decline"), canceled and refunded. An unpaid order expires after 30 minutes. `operator` ships paid orders in the console, which takes their stock out of the warehouse.

### Emails

No email leaves the machine. Read them in Mailpit at `http://localhost:8026`.

### Sample data

In development the API fills an empty Catalog with 24 products and images, and an empty Warehouse with stock for them. `Seed:Enabled` turns this on or off, and the API refuses to start with it in Production.

### Paying with Stripe

`Payments:Gateway` is `Fake` by default, and the API refuses to start with it in Production. [`docs/stripe.md`](docs/stripe.md) explains how to use Stripe test cards locally with `stripe listen`, and holds the checklist for checking the card form by hand.

**After pulling the new Orders module (slice 6), clear the local Postgres and RabbitMQ volumes once.** Old stock events and the queues of deleted consumers do not fit the new code, and sample data is only written to empty modules. Stop the AppHost, remove the Postgres and RabbitMQ containers, then run `docker volume ls` and `docker volume rm` for the two data volumes of this project.

Customers saved before registration existed belong to no account, so a migration deletes them, with their copies in Notifications, when the API starts.

Keycloak keeps no data volume, so registered accounts are lost when its container is recreated. The person can register again with the same email. For the same reason a changed realm export is imported the next time the AppHost starts. A `keycloak-data` volume left from an earlier version is no longer used and can be removed with `docker volume rm`.

## Running the Tests

The integration and HTTP tests start their own containers, so Docker must be running:

```bash
dotnet test modular-monolith.sln
```

The client's unit tests need no Docker: `npm test --prefix client -- --watch=false`.

The end-to-end tests use Playwright. They start the whole system themselves with `--E2E=true`, without volumes or persistent containers, so stop a running AppHost first:

```bash
npm install --prefix client
cd e2e
npm install
npx playwright install chromium
npm test
```

GitHub Actions runs the build and tests, the client build and unit tests, and the end-to-end tests for every pull request to `main`.

## Roadmap

The plan for finishing the shop, with every decision and the order of work, is in [`docs/spec.md`](docs/spec.md).

* [x] Frontend unit tests
* [x] Architectural boundary enforcement using **ArchUnitNET**
* [ ] Structured logging via **Serilog**
