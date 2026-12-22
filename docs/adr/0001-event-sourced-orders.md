# Event-source Orders with its own Marten store and no outbox

An order is a short process with money, stock and competing cancel and ship commands, so its history matters as much as its current state. We store it as one Marten stream per order, in a store that belongs to the Orders module alone, and publish integration events through a Marten subscription. Orders therefore uses neither EF Core nor the outbox table that Catalog and Customers use.

## Considered Options

- **Outbox rows written in the same transaction as the events.** Rejected: the event store is already a durable record of what has to be published, so an outbox would be a second copy of it.
- **One Marten store shared by Orders and Warehouse.** Rejected: each module would see the other's events, and both would have to use the same type of stream id.
- **A separate process manager.** Rejected: the order already records how far its process has got.

## Consequences

- Publishing depends on Marten's async daemon. Without it nothing leaves the module, and no error is raised.
- An order's methods return an event or an error and never change state themselves. Marten 9 can otherwise apply the same change twice.
- Stored events are never changed. New fields are optional, and a new meaning gets a new event type.
