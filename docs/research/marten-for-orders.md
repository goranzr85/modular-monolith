# Marten for Orders alongside EF Core

Research for [issue #12](https://github.com/goranzr85/modular-monolith/issues/12). It states facts, limits and options; it does not pick a design.

Versions: Marten 9.28.0 (`Directory.Packages.props`), which depends on JasperFx.Events 2.52.0. Marten links point at tag `V9.28.0`, JasperFx links at the commit the 2.52.0 package was built from.

Each claim is marked by its basis:

- **[doc]**: stated in official documentation.
- **[source]**: read in the library source for this version.
- **[repo]**: read in this repository.
- **[ran]**: observed in a throwaway console app using Marten 9.28.0, EF Core with Npgsql 10.0.3 and `postgres:16-alpine`. The app is not committed. It did not use RabbitMQ or run this repository's host.
- **[inferred]**: my conclusion, not stated by a source.

## Summary

1. **Async daemon.** It is off by default and is enabled with `.AddAsyncDaemon(DaemonMode.Solo | HotCold)`. The repo never calls it, so the Warehouse subscription does not run today. When first enabled, it will replay every existing Warehouse event unless a starting position is set.
2. **Delivery to RabbitMQ.** Marten saves progress only after the subscription returns, so a crash or exception repeats a whole page: duplicates are possible. This repo's publisher does not use publisher confirms, so messages can also be lost. End to end it is neither exactly-once nor strictly at-least-once.
3. **Projections.** Inline is updated in the append transaction, async is eventually consistent and needs the daemon, live is computed on read and not stored. `FetchForWriting` and `FetchLatest` work with all three for a single stream.
4. **Several modules.** Marten supports a separate store per module (`AddMartenStore<T>`) in the same database under different schemas. One shared store is also possible, but its event tables, stream identity type and daemon settings are then shared.
5. **Marten and EF Core in one transaction.** Supported. A Marten session can join EF Core's transaction, and `Marten.EntityFrameworkCore` can write EF entities inside Marten's transaction.
6. **Concurrency.** `FetchForWriting` gives an optimistic check that throws `ConcurrencyException`. A plain `Append` has no check.

## 1. The async daemon

### Enabling it

- The daemon is disabled by default and runs as an `IHostedService`. **[doc]** [Async daemon](https://github.com/JasperFx/marten/blob/V9.28.0/docs/events/projections/async-daemon.md)
- `AddAsyncDaemon(mode)` sets the mode and registers the hosted coordinator, for `Solo` and `HotCold` only. **[source]** [MartenServiceCollectionExtensions.cs#L782](https://github.com/JasperFx/marten/blob/V9.28.0/src/Marten/MartenServiceCollectionExtensions.cs#L782)
- `Solo` assumes there is never more than one running node. `HotCold` uses PostgreSQL advisory locks to run each projection on exactly one process. **[doc]** [Solo vs. HotCold](https://github.com/JasperFx/marten/blob/V9.28.0/docs/events/projections/async-daemon.md#solo-vs-hotcold)
- By default the `HotCold` lock keeps a transaction open while a node is leader; `Events.UseAdvisoryLockTransaction = false` changes that. **[doc]** Same page.

### Does the Warehouse subscription run today?

No.

- Subscriptions run within the async daemon. **[doc]** [Subscriptions](https://github.com/JasperFx/marten/blob/V9.28.0/docs/events/subscriptions.md)
- `AddWarehouseConsumers` calls `services.AddMarten(...)` and registers `IntegrationEventPublisher`, but nothing in `src/` or `test/` calls `AddAsyncDaemon` or builds a daemon. **[repo]** `src/Warehouse/Modular.Warehouse/ServiceRegistration.cs`
- With the same registration shape and no daemon, nothing was delivered in 8 seconds and no progress row was written. Marten printed `Warning: The async daemon is disabled.` to the console. The names listed after it were blank, because the message lists projections and not subscriptions. **[ran]**, and **[source]** [DocumentStore.cs#L647](https://github.com/JasperFx/marten/blob/V9.28.0/src/Marten/DocumentStore.cs#L647)
- The `Product` snapshot is inline, so it does not depend on the daemon. **[repo]**
- The Warehouse tests build their own `AddMarten` without the subscription, so they cannot detect this. **[repo]** `test/Modular.Warehouse.IntegrationTests/WarehouseDatabaseFixture.cs`

### What happens when it is switched on

- A new subscription starts at the beginning of the event store by default. `SubscribeFromPresent()`, `SubscribeFromSequence()` and `SubscribeFromTime()` change that. **[doc]** [Starting position](https://github.com/JasperFx/marten/blob/V9.28.0/docs/events/subscriptions.md#starting-position-of-subscriptions)
- Events appended while the daemon was off were delivered once it was enabled. **[ran]** The first deployment with the daemon would therefore publish all past stock changes. **[inferred]**
- `IntegrationEventPublisher` returns `null!` instead of `NullChangeListener.Instance`. **[repo]** Marten adds that null to its listener list. The resulting exception is caught and logged before and after commit, so progress is still saved. **[source]** [DocumentStore.EventStore.cs#L548-L578](https://github.com/JasperFx/marten/blob/V9.28.0/src/Marten/DocumentStore.EventStore.cs#L548-L578), [DocumentSessionBase.SaveChanges.cs#L199-L221](https://github.com/JasperFx/marten/blob/V9.28.0/src/Marten/Internal/Sessions/DocumentSessionBase.SaveChanges.cs#L199-L221). Progress did advance with a null listener. **[ran]**
- No event filter is set, so `ProductCreated` and `ProductDelisted` also reach the publisher and only log a warning. **[repo]**

## 2. Delivery guarantees when publishing to RabbitMQ

### What Marten does

- The daemon processes events in order. **[doc]** [Async daemon](https://github.com/JasperFx/marten/blob/V9.28.0/docs/events/projections/async-daemon.md)
- For each page, Marten calls `ProcessEventsAsync` first and then commits the progress update, together with any writes made through the supplied `operations`. **[source]** [DocumentStore.EventStore.cs#L548-L578](https://github.com/JasperFx/marten/blob/V9.28.0/src/Marten/DocumentStore.EventStore.cs#L548-L578)
- An exception that escapes `ProcessEventsAsync` rolls back the page and pauses the subscription, which restarts from its previous position. **[doc]** [Error handling](https://github.com/JasperFx/marten/blob/V9.28.0/docs/events/subscriptions.md#error-handling)

### Failure cases

| Case | Result | Basis |
| --- | --- | --- |
| Exception on event 2 of 3 | Event 1 delivered again about 6 seconds later, then 2 and 3 | [ran] |
| Process dies after publishing, before the progress commit | The page is published again on restart | [inferred] from the commit order; no process kill was tested |
| RabbitMQ is down | Publishing throws, and the subscription pauses and retries | [inferred] |
| An event that always fails | Retried without a limit, and blocks every later event | [inferred]; the restart loop has no attempt counter |
| Broker loses a message after the client sent it | Lost, because progress still advances | [inferred] from the missing confirms, below |

- A paused agent is restarted once it has been paused longer than `HealthCheckPollingTime` (default 5 seconds). **[source]** [ProjectionCoordinatorBase.cs#L364-L391](https://github.com/JasperFx/jasperfx/blob/57fb607bdb2416afc26d14a392cc1b62e34571a9/src/JasperFx.Events/Daemon/ProjectionCoordinatorBase.cs#L364-L391), [DaemonSettings.cs](https://github.com/JasperFx/jasperfx/blob/57fb607bdb2416afc26d14a392cc1b62e34571a9/src/JasperFx.Events/Daemon/DaemonSettings.cs)
- `SkipApplyErrors` (default true) covers projection code. An exception thrown by a subscription pauses it instead. **[source]** [SubscriptionExecutionBase.cs](https://github.com/JasperFx/jasperfx/blob/57fb607bdb2416afc26d14a392cc1b62e34571a9/src/JasperFx.Events/Daemon/SubscriptionExecutionBase.cs), confirmed with default settings **[ran]**
- To skip a bad event, the subscription must catch the error and call `controller.RecordDeadLetterEventAsync(event, ex)`. **[doc]** [Error handling](https://github.com/JasperFx/marten/blob/V9.28.0/docs/events/subscriptions.md#error-handling)
- **Documentation and behaviour differ.** The docs say `ReportCriticalFailureAsync(ex, lastProcessed)` keeps the work done so far. In my run, event 1 was reported as processed and was still delivered again. **[ran]** The likely reason is that the call cancels the execution before the page can commit. **[inferred]** from [SubscriptionAgent.cs#L151-L190](https://github.com/JasperFx/jasperfx/blob/57fb607bdb2416afc26d14a392cc1b62e34571a9/src/JasperFx.Events/Daemon/SubscriptionAgent.cs#L151-L190)

### What the repo's publisher adds

- `RabbitMqIntegrationEventPublisher` calls `CreateChannelAsync` without options and publishes with `mandatory: false`. **[repo]** `src/Common/Modular.Common/Messaging/RabbitMqIntegrationEventPublisher.cs`
- Publisher confirmations default to `false` in RabbitMQ.Client 7.2.2. **[source]** [CreateChannelOptions.cs](https://github.com/rabbitmq/rabbitmq-dotnet-client/blob/v7.2.2/projects/RabbitMQ.Client/CreateChannelOptions.cs)
- RabbitMQ says delivery to the broker can only be guaranteed with publisher confirms. **[doc]** [.NET API guide](https://www.rabbitmq.com/client-libraries/dotnet-api-guide)
- Even with confirms, duplicates remain possible, and RabbitMQ advises deduplicating or handling messages idempotently. **[doc]** [Reliability guide](https://www.rabbitmq.com/docs/reliability)
- Messages carry no message id. **[repo]** Marten events have an `Id` and a `Sequence` that could serve as a deduplication key. **[inferred]**
- The existing EF outbox jobs have the same shape: publish, then save `ProcessedOnUtc`. They can also publish twice, and share the missing confirms. **[repo]** `src/Orders/Modular.Orders.Infrastructure/BackgroundJobs/ProcessOutboxMessagesJob.cs`, **[inferred]**

### Options

- Keep a direct-publish subscription, with confirms and idempotent consumers.
- Have the subscription write outbox rows through `operations`. They commit with the progress update, and a separate job publishes them. That job still delivers at least once. **[inferred]**
- Use a returned `IChangeListener`, the hook Marten added for transactional outboxes such as Wolverine's. **[doc]** [Subscriptions](https://github.com/JasperFx/marten/blob/V9.28.0/docs/events/subscriptions.md) Publishing from its after-commit callback alone would risk loss instead of duplicates. **[inferred]**

## 3. Inline, async and live projections

| | Inline | Async | Live |
| --- | --- | --- | --- |
| When it runs | In the append transaction | In the background daemon | On each read |
| Stored | Yes | Yes | No |
| Consistency | Immediate | Eventual | Immediate |
| Needs the daemon | No | Yes | No |
| Cost falls on | The write | Background work and lag | The read, growing with stream length |

Basis: **[doc]** [Projections](https://github.com/JasperFx/marten/blob/V9.28.0/docs/events/projections/index.md), [Inline](https://github.com/JasperFx/marten/blob/V9.28.0/docs/events/projections/inline.md), [Live](https://github.com/JasperFx/marten/blob/V9.28.0/docs/events/projections/live-aggregates.md). The cost row is **[inferred]**.

When each fits, **[inferred]** from those properties:

- **Inline:** state that must be right immediately after a command, or lists that must show the change at once.
- **Async:** views across many streams, or views where a short delay is acceptable.
- **Live:** short streams read one at a time, and state at an earlier version or time.

Details that matter for Orders:

- `FetchForWriting` works with any single-stream lifecycle, but not with multi-stream projections. **[doc]** [Command handler workflow](https://github.com/JasperFx/marten/blob/V9.28.0/docs/scenarios/command_handler_workflow.md)
- `FetchLatest` returns the current state for any lifecycle. For async it applies the events the daemon has not reached yet. **[doc]** [Reading aggregates](https://github.com/JasperFx/marten/blob/V9.28.0/docs/events/projections/read-aggregates.md)
- `QueryForNonStaleData` makes a query wait for an async projection to catch up, and it can time out. **[doc]** Same page.
- Marten 9 appends in `QuickWithServerTimestamps` mode by default, where inline projections cannot read the event version or sequence. **[doc]** [Appending events](https://github.com/JasperFx/marten/blob/V9.28.0/docs/events/appending.md), [Migration guide](https://github.com/JasperFx/marten/blob/V9.28.0/docs/migration-guide.md)
- **Do not mutate the fetched aggregate before appending.** Marten 9 sets `UseIdentityMapForAggregates = true` by default, so the change can be applied twice in an inline snapshot. **[doc]** [Migration guide](https://github.com/JasperFx/marten/blob/V9.28.0/docs/migration-guide.md) Adding 5 to an aggregate at 10 and then appending the matching event stored 20, while replaying the stream gave 15. **[ran]**
- The current `Order` methods change state and then raise an event, which is that pattern. **[repo]** `src/Orders/Modular.Orders/UseCases/Orders/Models/Order.cs`. Moving it to Marten unchanged with an inline snapshot would hit this, unless the setting is turned off. **[inferred]**
- Warehouse handlers also mutate a `Product`, but one loaded by a separate `LoadAsync` before `FetchForWriting`. I did not test that variant. **[repo]**

## 4. Several modules, one host, one database

### Separate stores

- `AddMartenStore<T>()` adds further stores beside `AddMarten()`. The docs name modular monoliths as a use, and allow different schemas in one database. **[doc]** [Ancillary stores](https://github.com/JasperFx/marten/blob/V9.28.0/docs/configuration/hostbuilder.md#ancillary-marten-stores)
- `T` must be a **public** interface that extends `IDocumentStore`. Handlers inject `T` and open sessions from it. **[doc]** Same page.
- Each store has its own options and its own `AddAsyncDaemon` call. **[doc]** Same page.
- `HotCold` lock ids include the event schema name, so stores in different schemas get different locks. **[source]** [IProjectionDistributor.cs](https://github.com/JasperFx/jasperfx/blob/57fb607bdb2416afc26d14a392cc1b62e34571a9/src/JasperFx.Events/Daemon/IProjectionDistributor.cs)
- Two stores in two schemas of one database, each with a `HotCold` daemon in one host, each delivered only their own events. **[ran]**
- A projection in one store must not take another store in its constructor, because startup can deadlock. Inject `Lazy<T>`. **[doc]** [Ancillary stores in projections](https://github.com/JasperFx/marten/blob/V9.28.0/docs/events/projections/ancillary-stores.md)

### One shared store

- `AddMarten` registers one `IDocumentStore` singleton. Other modules can add configuration through `ConfigureMarten`. **[source]** [MartenServiceCollectionExtensions.cs](https://github.com/JasperFx/marten/blob/V9.28.0/src/Marten/MartenServiceCollectionExtensions.cs)
- Warehouse already uses `AddMarten`, so it owns the default `IDocumentStore`. **[repo]** A second `AddMarten` call from Orders would replace it for Warehouse's handlers, because the container resolves the last registration. **[inferred]**

| | Separate stores | Shared store |
| --- | --- | --- |
| Event tables and sequence | One set per schema | One set for all modules |
| Stream identity (`Guid` or string) | Chosen per module | One choice; Warehouse uses strings, Orders ids are `Guid` |
| Subscriptions | See only their module's events | See all events unless filtered |
| Atomic append across modules | Not through one session | Possible in one session |
| Running cost | A daemon and connections per store | One daemon |

This table is **[inferred]** from the store options being per store. A shared store would also need one place that knows about both modules, which bears on the rule that modules share only integration events.

Both modules' EF contexts already use the schemas `Orders` and `Warehouse`, and Warehouse keeps its Marten tables and EF tables in the same schema. **[repo]**

## 5. Marten events and EF Core rows in one transaction

Supported in two directions. Both need the same database, which this repo has.

### A. Marten joins EF Core's transaction

- `SessionOptions.ForTransaction(npgsqlTransaction)` enlists a session in an existing transaction. By default `SaveChangesAsync` then does not commit it. **[doc]** [Sessions](https://github.com/JasperFx/marten/blob/V9.28.0/docs/documents/sessions.md#enlisting-in-existing-transactions), **[source]** [SessionOptions.cs](https://github.com/JasperFx/marten/blob/V9.28.0/src/Marten/Services/SessionOptions.cs)
- I passed it the transaction from EF Core's `BeginTransactionAsync`. Rollback left no EF row, stream or inline snapshot; commit kept all three. **[ran]**

```csharp
await using var tx = await db.Database.BeginTransactionAsync(ct);
await db.SaveChangesAsync(ct);
await using var session = store.LightweightSession(
    SessionOptions.ForTransaction((NpgsqlTransaction)tx.GetDbTransaction()));
// append events
await session.SaveChangesAsync(ct);
await tx.CommitAsync(ct);
```

- `TransactionScope` is also supported, but Marten cannot create or migrate its tables in such a session. **[doc]** [Sessions](https://github.com/JasperFx/marten/blob/V9.28.0/docs/documents/sessions.md#enlisting-in-existing-transactions)

### B. EF Core joins Marten's transaction

- The `Marten.EntityFrameworkCore` package projects events into EF entities and calls the context's `SaveChangesAsync` inside Marten's transaction. It works inline, async and live. **[doc]** [EF Core projections](https://github.com/JasperFx/marten/blob/V9.28.0/docs/events/projections/efcore.md)
- Version 9.28.0 exists and targets .NET 10 with EF Core 10. The repo does not reference it. **[source]** [nuspec](https://api.nuget.org/v3-flatcontainer/marten.entityframeworkcore/9.28.0/marten.entityframeworkcore.nuspec), **[repo]** I did not run this package.
- **Migration overlap.** It registers the tables of the whole `DbContext` with Marten's own schema migration. **[source]** [EfCoreProjectionExtensions.cs](https://github.com/JasperFx/marten/blob/V9.28.0/src/Marten.EntityFrameworkCore/EfCoreProjectionExtensions.cs) `OrderDbContext` is migrated by EF at startup, so two tools would manage the same tables. **[inferred]**
- For other uses, Marten sessions accept an `ITransactionParticipant`, which runs just before commit. **[source]** [ITransactionParticipant.cs](https://github.com/JasperFx/marten/blob/V9.28.0/src/Marten/ITransactionParticipant.cs)

### Limits

- This does not make publishing to RabbitMQ atomic. Section 2 still applies. **[inferred]**
- An open transaction that may have reserved event sequence numbers holds back the daemon's high-water mark. Long shared transactions therefore delay subscriptions and async projections. **[doc]** [Sequence gaps](https://github.com/JasperFx/marten/blob/V9.28.0/docs/events/projections/async-daemon.md#sequence-gaps-and-the-high-water-mark)
- It allows writing events and outbox rows together, so the existing outbox job could publish Orders events without the daemon. **[inferred]**
- The current Orders outbox has a second gap besides the unregistered job. `RegisterOrderModule` does not add `EventsToOutboxMessagesInterceptors`, while Catalog and Customers do, and nothing else writes Orders outbox rows. **[repo]** `src/Orders/Modular.Orders/ServiceRegistration.cs`

## 6. Optimistic concurrency on streams

| API | Check | On conflict |
| --- | --- | --- |
| `FetchForWriting<T>(id)` | Version read at fetch, checked at save | `ConcurrencyException` at save |
| `FetchForWriting<T>(id, expectedVersion)` | Also checks the caller's version | `ConcurrencyException` at fetch or save |
| `FetchForExclusiveWriting<T>(id)` | Row lock on the stream | Others wait |
| `StartStream(id, ...)` | Stream must not exist | `ExistingStreamIdCollisionException` |
| `Append(id, events)` | None | Both writers succeed |

Basis: **[doc]** [Command handler workflow](https://github.com/JasperFx/marten/blob/V9.28.0/docs/scenarios/command_handler_workflow.md), [Appending events](https://github.com/JasperFx/marten/blob/V9.28.0/docs/events/appending.md). All rows except the exclusive lock were confirmed. **[ran]**

- The save-time conflict was an `EventStreamUnexpectedMaxEventIdException`, which derives from `ConcurrencyException`. The Warehouse handlers' existing `catch (ConcurrencyException)` therefore covers it. **[ran]**, **[repo]**
- `Append(id, expectedVersion, events)` needs `EventAppendMode.Rich`, which is no longer the default. The docs recommend `FetchForWriting`. **[doc]** [Appending events](https://github.com/JasperFx/marten/blob/V9.28.0/docs/events/appending.md)
- If a handler appends nothing, no check happens unless `stream.AlwaysEnforceConsistency = true`. **[doc]** [Command handler workflow](https://github.com/JasperFx/marten/blob/V9.28.0/docs/scenarios/command_handler_workflow.md#enforcing-consistency-without-appending-events)
- Marten does not retry a conflicting command for you; the handler decides whether to reload and retry or return a conflict. **[inferred]**

## Not confirmed

- Behaviour with a real RabbitMQ broker, including an outage or a lost message.
- A process killed between publishing and the progress commit.
- `HotCold` failover between two running hosts.
- `Marten.EntityFrameworkCore` against `OrderDbContext`, including how it interacts with EF migrations.
- Whether the `ReportCriticalFailureAsync(ex, lastProcessed)` mismatch is a known Marten issue; I did not search its tracker.
- Performance or connection counts with two daemons.

## Questions for the design tickets

1. How do Orders events leave the module: a Marten subscription, or outbox rows written in the same transaction?
2. Should the publisher use confirms, and what is the message id that consumers deduplicate on?
3. When the Warehouse daemon is enabled, should past events be published or skipped?
4. What should happen to an event that can never be published: block the subscription, or record a dead letter and continue?
5. Separate stores or a shared one, and who owns the default `IDocumentStore`?
6. Does `Order` become a decide-then-append model, or keep mutating methods with `UseIdentityMapForAggregates` off?
7. Which Orders data stays in EF Core, for example the local `Products` copy, and must it commit with the events?
8. Will the host ever run more than one instance? That decides between `Solo` and `HotCold`.
