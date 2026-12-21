# Scalable Modular Monolith & Event-Driven Backend (.NET)

A production-ready reference architecture demonstrating how to build a **fault-tolerant Modular Monolith** in .NET. Designed for systems that require strict data consistency, clear domain boundaries, and zero-data-loss asynchronous messaging without the operational overhead of premature microservices.

## Architecture Overview

```mermaid
flowchart LR
    Client[Client App] -->|JWT / OIDC| Keycloak[Keycloak RBAC]
    Client -->|REST API| API[ASP.NET Core Host]

    subgraph Modular Monolith
        API --> ModA[Module A]
        ModA -->|Transactional Write| DB[(Database + Outbox)]
        DB -->|Background Relay| Bus[Async Event Bus]
        Bus --> ModB[Module B]
        ModB <-->|Cache-Aside| Redis[(Redis Cache)]
    end
```

## Key Architectural Highlights

* **Zero-Data-Loss Messaging (Outbox Pattern):** Guarantees atomic persistence of domain state and integration events within the same database transaction, preventing message loss during service interruptions.
* **Event Sourcing & Auditability:** Captures state transitions as an immutable sequence of domain events, providing full audit trails and deterministic state reconstruction.
* **Strict Module Isolation:** Enforces clear domain boundaries with asynchronous inter-module communication, keeping the codebase maintainable and ready for future microservice extraction if needed.
* **Security & Access Control:** Integrated **Keycloak** authentication with Role-Based Access Control (**RBAC**).
* **High-Throughput Caching:** Distributed caching layer powered by **Redis** to minimize database load on read-heavy endpoints.
* **Cloud-Native Orchestration:** Local development, service discovery, and telemetry orchestrated via **.NET Aspire**.

## Tech Stack

* **Core:** .NET / ASP.NET Core, C#
* **Architecture:** Modular Monolith, Event Sourcing, Outbox Pattern, CQRS
* **Data & Caching:** Relational DB, Redis
* **Identity & Security:** Keycloak (OIDC / RBAC)
* **DevOps & Tooling:** .NET Aspire, Docker Compose, GitHub Actions, Central Package Management (`Directory.Packages.props`)

## Getting Started

1. **Clone the repository:**
   ```bash
   git clone https://github.com
   cd modular-monolith
   ```
2. **Run with .NET Aspire:**
   Ensure Docker Desktop is running (required for Redis and Keycloak containers), then start the AppHost project:
   ```bash
   dotnet run --project src/ModularMonolith.AppHost
   ```

## Roadmap

* [ ] Automated integration testing suite with **Testcontainers** and **WireMock**
* [ ] Architectural boundary enforcement using **NetArchTest**
* [ ] End-to-end distributed tracing with **OpenTelemetry** and structured logging via **Serilog**
* [ ] Automated static code analysis in CI pipeline
