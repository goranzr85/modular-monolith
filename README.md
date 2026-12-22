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

* **Outbox pattern:** domain state and events are saved in the same database transaction, then published to RabbitMQ by a background job with retries.
* **Event sourcing:** the Warehouse module stores stock changes as an event stream with **Marten**.
* **Module isolation:** modules communicate asynchronously through public integration events.
* **CQRS without a mediator library:** each use case has its own command and handler, injected directly into the endpoint.
* **Security:** **Keycloak** authentication with permission-based authorization on the endpoints.
* **Payments:** the Payments module charges through **Stripe** test payment methods.
* **Observability:** **OpenTelemetry** tracing and metrics, with trace context propagated across the outbox and message broker.
* **Local orchestration:** **.NET Aspire** starts the API, client, PostgreSQL, RabbitMQ and Keycloak together.

## Tech Stack

* **Backend:** .NET 10, ASP.NET Core, Carter, EF Core, Marten, FluentValidation, ErrorOr, Quartz
* **Frontend:** Angular 22, Tailwind CSS (see [`client/README.md`](client/README.md))
* **Data & Messaging:** PostgreSQL, RabbitMQ
* **Identity:** Keycloak (OIDC)
* **Testing:** xUnit, Testcontainers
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
3. **Set a Stripe test secret key** (needed only to process payments):
   ```bash
   dotnet user-secrets set "Stripe:SecretKey" "<your Stripe test key>" --project src/Modular.WebApi
   ```
4. **Run everything with .NET Aspire:**
   ```bash
   dotnet run --project src/modular-monolith.AppHost
   ```
5. **Configure Keycloak once** so the client can log in: follow [One-time setup: Keycloak](client/README.md#one-time-setup-keycloak).

The client runs on port 4200. Database migrations are applied when the API starts.

## Running the Tests

The integration tests start their own containers, so Docker must be running:

```bash
dotnet test modular-monolith.sln
```

The same build and tests run in GitHub Actions for every pull request to `main`.

## Roadmap

The plan for finishing the shop, with every decision and the order of work, is in [`docs/spec.md`](docs/spec.md).

* [ ] Frontend unit tests
* [ ] Architectural boundary enforcement using **ArchUnitNET**
* [ ] Structured logging via **Serilog**
