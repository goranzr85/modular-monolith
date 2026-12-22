# Spec: finish the shop from browsing to delivery

A shopper can browse, order and pay, an operator can ship, and architecture, integration and end-to-end tests cover the whole flow. This file assembles the decisions from [map #11](https://github.com/goranzr85/modular-monolith/issues/11) and says in which order to build them.

It describes the target, not today's code. The number after a heading is the ticket with the full reasoning. Terms are defined in [`GLOSSARY.md`](../GLOSSARY.md), and hard-to-reverse choices in [`docs/adr/`](adr).

- [Part 1: Decisions](#part-1-decisions)
- [Part 2: Slices](#part-2-slices)
- [Defects in today's code](#defects-in-todays-code)
- [Not confirmed yet](#not-confirmed-yet)

## Scope

**In:** a storefront next to the existing operator console in one Angular app; event-sourced Orders and Warehouse; payment by card through Stripe in test mode; email to a local Mailpit; one host and one database with a schema per module.

**Out:** partial shipments and returns of goods, extracting services or separate databases, discounts, taxes, shipping fees, reviews, several currencies, checkout without an account, SMS, withdrawing a product from sale, Serilog.

# Part 1: Decisions

## 1. Order lifecycle (#16)

A cart is an intention: it reserves nothing and guarantees no price. An order exists once the customer places it. Its items, quantities and prices are then fixed.

| State | Meaning | Next |
|---|---|---|
| `Placed` | Stock is being reserved | `AwaitingPayment`, `Canceled` |
| `AwaitingPayment` | Stock is reserved, the customer has 30 minutes to pay | `Paid`, `Canceled` |
| `Paid` | Money is taken, waiting for an operator | `Shipped`, `Canceled` |
| `Shipped` | An operator confirmed the shipment | end |
| `Canceled` | Ended without a shipment, with a reason | end |

- **Reasons:** `OutOfStock`, `PaymentExpired`, `CanceledByCustomer`, `CanceledByOperator`.
- Stock is reserved before payment, for the whole order or not at all.
- A declined card leaves the order in `AwaitingPayment`; the customer may try again until the deadline.
- A customer cancels their own order and an operator any order, both only until the shipment is confirmed.
- Orders decides when commands collide. The first one recorded wins, and the other gets 409.
- An operator ships a whole order through Orders. Warehouse deducts the stock afterwards.
- A payment that arrives after cancellation is refunded in full. A refund is always the full amount and is not a state of the order.

## 2. Modules (#17)

- A module may reference its own projects, `Modular.Common`, `Modular.Authorization` and other modules' `IntegrationEvents` projects. Only `Modular.WebApi` sees every module.
- Modules talk only through messages. There are no calls into another module, and each module reads and writes only its own schema.
- Domain events stay inside. A public message is a separate type from `Modular.<Module>.IntegrationEvents`; no type is both.
- The endpoint, command and handler of one use case share a namespace under `UseCases`. A slice does not use another slice's handler.
- Every endpoint requires a permission or is explicitly anonymous. Handlers, commands and consumers are `internal`.
- ArchUnitNET and a test over the `.csproj` files check this. There are no exceptions; a rule enters CI together with the fix that satisfies it.

| Module | Stores | Publishes from |
|---|---|---|
| Catalog | EF Core | Outbox |
| Customers | EF Core | Outbox |
| Orders | Marten, own store, schema `Orders` | Marten subscription |
| Warehouse | Marten, own store, schema `Warehouse` | Marten subscription |
| Payments | EF Core, schema `Payments` | Outbox |
| Notifications | EF Core, with an inbox | Nothing |

Every module identifies a product by SKU.

## 3. Messages (#19, #20, #22, #23, #24)

| Message | From | To | Effect |
|---|---|---|---|
| `ProductChanged` | Catalog | Orders, Warehouse | Creates or updates the copy of the product |
| `CustomerChanged` | Customers | Notifications | Creates or updates the copy of the customer |
| `ReserveStock` | Orders | Warehouse | Tries to reserve every item of the order |
| `StockReserved` | Warehouse | Orders | `AwaitingPayment`; the deadline starts |
| `StockReservationRejected`, with the missing items | Warehouse | Orders | `Canceled` (`OutOfStock`) |
| `RequestPayment(OrderId, CustomerId, Amount)` | Orders | Payments | The payment can be made |
| `PaymentSucceeded`, with our payment id | Payments | Orders | `Paid` |
| `OrderPaid` | Orders | Notifications | Email |
| `OrderShipped` | Orders | Warehouse, Notifications | Closes the reservation, lowers on hand; email |
| `OrderCanceled`, with the reason, missing items and whether the order was paid | Orders | Warehouse, Payments, Notifications | Releases the reservation; cancels or refunds the payment; email |
| `PaymentRefunded` | Payments | Notifications | Email |

`OrderPaid`, `OrderShipped` and `OrderCanceled` carry the customer id, items and total. `OrderPaid` and `OrderShipped` also carry the recipient and address, for the emails.

### Publishing

- Only outbox jobs and Marten subscriptions publish. A handler never saves and then publishes by itself.
- Every message has a stable id, sent as the AMQP `MessageId` and logged: the outbox row id or the Marten event id.
- Publisher confirms are on. An unconfirmed message is published again. `mandatory` stays off, so all consumers declare their queues before publishing starts.
- Outbox jobs publish in order of time and save after every message.
- An event that can never be published is recorded as failed, logged as an error and skipped. When the broker is unavailable, nothing is skipped.
- The Marten async daemon runs in `HotCold` mode in both stores. The Warehouse subscription starts from the beginning.

### Consuming

- A duplicate is recognized by state the module already has. Only Notifications has an inbox, keyed by message id.
- A repeated or outdated message is acknowledged and ignored. A message about an unknown order or product is an error and is retried. **One exception:** `OrderCanceled` for an order that Payments or Warehouse does not know is remembered, and a later `RequestPayment` or `ReserveStock` is ignored.
- Five attempts with pauses of 1, 5, 15 and 30 seconds, then the dead-letter queue with a log entry and a metric. A person returns messages from there.
- `ProductChanged` and `CustomerChanged` carry the full current state and a growing version. The consumer creates a missing copy and ignores versions that are not newer.

### Accepted limits

- An order in `Placed` for more than 5 minutes is logged as an error and counted, but not canceled. The customer can cancel it.
- An email can be sent twice if the process stops between sending and saving.
- Processed outbox and inbox rows are not deleted.

## 4. Orders (#22, #21)

One stream per order, identified by `OrderId`.

| Event | Carries | New state |
|---|---|---|
| `OrderPlaced` | customer, items (SKU, name, price, quantity), recipient and shipping address, total | `Placed` |
| `OrderStockReserved` | payment deadline | `AwaitingPayment` |
| `OrderPaid` | payment id | `Paid` |
| `OrderShipped` | operator | `Shipped` |
| `OrderCanceled` | reason, missing items | `Canceled` |

- **Decide, then append:** a method checks the state and returns an event or an error. Only applying an event changes state. State for decisions is computed from the stream each time.
- **`OrderView`**, one document per order, serves the screens and is updated in the same transaction.
- Each incoming message has a small handler that gives the order one command. There is no process manager.
- **Payment deadline:** a Quartz job runs every minute and cancels overdue orders with the ordinary command. The same job reports orders stuck in `Placed`.
- **Product copy:** a Marten document with SKU, name, price and version.
- Stored events never change. New fields are optional, and a new meaning gets a new event type.

## 5. Stock (#19)

- Warehouse alone owns stock. **Available** is **on hand** minus **reserved**.
- An order is reserved whole or not at all, in one transaction. When two compete for the last piece, the first recorded wins and the other is checked again and rejected.
- One reservation per order. Only Orders ends it, by canceling or shipping; Warehouse has no timer. Warehouse remembers a closed reservation.
- A write-off cannot go below the reserved quantity. The operator gets the orders that hold the stock.
- Shoppers see a label, never a number: `InStock`, `FewLeft` (5 or fewer available) or `OutOfStock`.

## 6. Payment and refund (#20)

1. When stock is reserved, Orders sends `RequestPayment`. Payments stores the payment and does not call Stripe yet.
2. The payment page asks for a `client_secret`. Payments creates the PaymentIntent, with the order id as idempotency key, and stores its id.
3. The Payment Element confirms it in the browser, including 3-D Secure and declined cards.
4. The webhook saves the result and an outbox row in one transaction. Only this makes a payment paid.

- One PaymentIntent per order, cards only, through the Payment Intents API.
- The `client_secret` goes only to the customer of the order. An unknown or someone else's payment gives 404, a paid or canceled one 409.
- Webhook: a bad signature gives 400. An unknown PaymentIntent gives 200 and a warning.
- An order under 0.50 USD is refused when it is placed.

**On `OrderCanceled`:** an unpaid PaymentIntent is canceled; a paid one is refunded in full, also when Stripe answers that it was already paid. The consumer only records what has to be done. A Quartz job calls Stripe and retries until Stripe accepts.

**Refund:** `Pending`, then `Completed` or `Failed` from the webhook only. `Completed` can still become `Failed`. Operators see failed refunds and settle them outside the application.

**Gateway:** `Payments:Gateway` is `Stripe` or `Fake`. With `Fake` the page shows "Pay" and "Decline", and the result goes through the same code as the webhook. `Fake` is the default locally, and the host refuses to start with it in Production. Real Stripe locally needs `stripe listen`. Versions are `Stripe.net` 53.3.0 and `@stripe/stripe-js` 10.x.

## 7. Customers and permissions (#21)

- `Customer.Id` is the `sub` of the token ([ADR 0003](adr/0003-customer-id-is-keycloak-user-id.md)). A `sub` that is missing or not a GUID gives 403.
- `PUT /api/my/profile` creates or updates the customer. The storefront sends it at every checkout before placing the order.
- A customer has a first, middle and last name, an email, an optional phone and one shipping address. The email comes from the token and is not unique here, because Keycloak guarantees that.
- The order carries its own recipient and address. Changing the profile does not change placed orders.
- Operators can see customers, not create or edit them.

| Realm role | Permissions |
|---|---|
| `shopper`, part of the default role | `customer:own`, `order:place`, `order:own`, `payment:own` |
| `operator`, assigned by hand | `catalog:create`, `catalog:update`, `customer:view`, `order:view`, `order:ship`, `order:cancel`, `payment:view`, `warehouse:view`, `warehouse:update` |

- Everything a shopper owns is under `/api/my`. These routes take the customer from the token and never from the request. A missing order and someone else's order both give 404.
- **Keycloak:** the realm export holds registration, roles, redirects for port 4200 and two users with fixed ids, `shopper` and `operator`. The default role keeps its `account` roles. `verifyEmail` and direct access grants are off, and `eshop-confidential` is deleted. Keycloak has no data volume, so a changed export is always imported.

## 8. API (#24)

- **Lists:** `?page=1&pageSize=20&search=`, answered with `{ items, page, pageSize, totalCount }`; `pageSize` at most 100. Out of range gives 400, a page past the end is empty, and every sort ends with a unique key.
- **Search** ignores case and matches part of the text; `%` and `_` are ordinary characters.
- **JSON:** enums as text, money as a plain number in USD, times in UTC. Errors are Problem Details with one message; a conflict is 409.
- **SKU:** 1 to 15 capital letters, digits and hyphens. It cannot be changed.

| Endpoint | Who | Module |
|---|---|---|
| `GET /api/products`, `GET /api/products/{sku}`, `GET /api/products/{sku}/image` | everyone | Catalog |
| `POST /api/products`, `PUT /api/products/{sku}`, `PUT /api/products/{sku}/image` | operator | Catalog |
| `GET /api/availability?sku=A&sku=B`, up to 100 | everyone | Warehouse |
| `GET /api/stock`, `GET /api/stock/{sku}`, `POST /api/stock/{sku}/receive`, `/increase`, `/decrease` | operator | Warehouse |
| `GET`, `PUT /api/my/profile` | shopper | Customers |
| `GET /api/customers`, `GET /api/customers/{id}` | operator | Customers |
| `GET`, `POST /api/my/orders`, `GET /api/my/orders/{id}`, `POST /api/my/orders/{id}/cancel` | shopper | Orders |
| `GET /api/orders`, `GET /api/orders/{id}`, `POST /api/orders/{id}/ship`, `/cancel` | operator | Orders |
| `GET /api/my/payments/{orderId}`, `POST /api/my/payments/{orderId}/client-secret`, `/fake-result` (fake gateway only) | shopper | Payments |
| `GET /api/payments/{orderId}`, `GET /api/payments?refundStatus=Failed` | operator | Payments |
| `POST /api/payments/webhook` | Stripe, by signature | Payments |

- **Search covers** name and SKU for products, name and email for customers, order number and recipient for orders. Orders are also filtered by state and customer. The order number is the first 8 characters of the id.
- **The browser combines modules**, by SKU or order id. A missing second answer does not block the page. A SKU that Warehouse does not know is `OutOfStock`.
- **Images** are in Postgres in a table of the Catalog schema: one per product, JPEG, PNG or WebP recognized by content, at most 1 MB. The address contains a hash of the content.
- **Editing a product** sends the version that was read; 409 means somebody else saved first. A price is above zero with at most two decimals.

### Placing an order

- The client sends the order id, items as SKU, quantity and the price it showed, and the recipient and address.
- The price that counts is in Orders' copy at that moment. If any price differs, up or down, the answer is 409 with the current prices and nothing is placed. An unknown SKU is a 409 naming it.
- The same order id again from the same customer returns the existing order with 200. From someone else it is a 409 without details.
- Limits: 1 to 99 per item, 1 to 50 items, no SKU twice, a total from 0.50 to 999,999.99 USD.

## 9. Storefront (#18)

Separate pages, as in variant A of the [prototype](https://github.com/goranzr85/modular-monolith/tree/prototype/storefront/client/src/app/prototype): `/`, `/products/:sku` and `/cart` for everyone; `/checkout`, `/orders` and `/orders/:id` after sign-in. The console is under `/console` with its own header. Browsing works without Keycloak. Sign-out leads to `/`.

**Cart**

- In `localStorage`: SKU, quantity and the price last seen. It belongs to the browser, and sign-in does not touch it.
- Emptied by the ordered quantities once the order is `AwaitingPayment`. An `OutOfStock` order leaves it unchanged. "Order again" on a canceled order puts the items back.
- Checkout creates the order id and keeps it until the outcome is known, so placing twice gives one order. After a cancellation the next checkout has a new id.
- Sign-out empties the cart; an expired session does not. Open tabs follow each other.
- After a 409, checkout shows the prices from the answer, not from the catalog, and the customer confirms again.

**Waiting**

- The order page polls every 2 seconds, every 10 after half a minute, and not in a hidden tab or once nothing can change.
- It says what is happening in each wait: reserving, taking longer (after 15 seconds), preparing payment, confirming payment. While confirming, it does not offer to pay again, also after a reload.
- It shows the time left to pay. The server decides when the time is up.

## 10. Operator console (#24)

| Screen | Content |
|---|---|
| Orders | Opens on `Paid`, oldest first. Other states newest first |
| Order | Recipient, address, SKU, name and quantity, time of each step, payment and refund. "Confirm shipment", "Cancel and refund" |
| Products | List with search; create, and edit with current values and image |
| Stock | On hand, reserved, available; receive and adjust from the row |
| Customers | List and details, read only, with a link to their orders |
| Failed refunds | Orders whose refund failed, with a count in the menu |

Shipping needs no extra input. After a 409 the order is loaded again. A refused write-off lists the orders that hold the stock.

## 11. Emails (#18)

Plain text, in English, with a link to the order page, over SMTP to Mailpit.

| Email | Sent on | Says |
|---|---|---|
| Order confirmed | `OrderPaid` | Items, total, address, can be canceled until it ships |
| Order shipped | `OrderShipped` | Items and address |
| Order canceled | `OrderCanceled` | Reason, what was missing, whether a refund follows |
| Money returned | `PaymentRefunded` | Amount |

The inbox job saves after every email. If the customer is not known yet or SMTP is down, it tries again for 24 hours, then marks the message as failed and logs an error. A failed refund sends no email.

## 12. Tests and CI (#25)

| Level | Covers |
|---|---|
| Architecture | The rules in section 2, and that `/api/my` routes need a shopper permission |
| Module | Handlers, consumers, jobs and projections, with Testcontainers. Most tests |
| HTTP | Every endpoint without a token, with a wrong permission, for someone else's order; error formats; signed webhooks; one order through all modules |
| Frontend unit | Cart and checkout logic, with Vitest |
| End to end | Five scenarios, with Playwright for TypeScript in `e2e/` |

**End-to-end scenarios:** (1) purchase, shipment and both emails; (2) declined, paid, canceled, refunded; (3) out of stock with the cart unchanged; (4) a new shopper registers and keeps the cart; (5) a new product appears in the storefront.

**Replaced in tests:** Stripe by the fake gateway and signed payloads, email by Mailpit, time by a fake `TimeProvider`, Keycloak by a test sign-in except end to end. The Payment Element is checked by hand.

**Message cases with a test:** every consumer twice with the same message; cancellation before `ReserveStock` and `RequestPayment`; an older version after a newer one; payment after cancellation; cancel against ship; payment against the deadline; two orders for the last piece; broker unavailable; an event without a mapping; the same message id on republishing; five attempts and the dead-letter queue.

**Pull request:** three required jobs in parallel, `build-and-test` (limit 10 minutes), `client` (5) and `e2e` (15). The goal is a result within 10 minutes. If `e2e` stays above that, it moves to `main` plus a label.

**Running:** `--E2E=true` starts the AppHost without volumes, persistent containers and pgAdmin, on the same ports. The API has a health check there. Job intervals are a setting: 2 seconds by default, half a second in tests.

**Seed data:** Catalog creates 24 products with images and Warehouse stock for them, including one with 3 pieces and one with none. It runs with `Seed:Enabled` when the module is empty, by default in development. The host refuses to start with it in Production.

## 13. Tracing (#25)

- Every span and log entry about an order carries `order.id`.
- Each step stays its own trace, linked to the one that caused it. An order is not one long trace, because people decide when to pay and ship.
- Both Marten stores keep the correlation id of events, which carries the link.

# Part 2: Slices

Build them in this order. Each is one or more pull requests, leaves `main` working, and is done when its criteria are met and CI is green. A slice also updates `README.md`, `client/README.md` and `CLAUDE.md` where they stop being true, and adds the tests from section 12 for what it builds.

| # | Slice | End-to-end scenario it adds |
|---|---|---|
| 1 | A fresh clone signs in | A simple sign-in, to measure the job |
| 2 | Boundaries are enforced | |
| 3 | Messages are not lost silently | |
| 4 | Browse the shop | 5 |
| 5 | Cart, account and address | 4 |
| 6 | Place an order | 3 |
| 7 | Pay with the fake gateway | 2 |
| 8 | Ship | 1, without emails |
| 9 | Emails | 1, complete |
| 10 | Real cards | |

## Slice 1: A fresh clone signs in

The realm export with roles, redirects and both users; no Keycloak volume; the `--E2E=true` mode and the API health check; the `client` and `e2e` jobs. Registration stays off until slice 5, because today any signed-in user can read any customer. The `operator` role also gets the old permissions that endpoints still check; the slice that removes such an endpoint removes them.

- [ ] After a clone and the documented commands, `operator` signs in to the console with no step in the Keycloak admin pages.
- [ ] `shopper` signs in and sees no operator area.
- [ ] After a change to the realm export, the next start uses it.
- [ ] Sign-out does not end on "not found".
- [ ] A pull request that breaks the client build fails.
- [ ] The `e2e` job signs in on a GitHub runner. Its time is written in the pull request and compared with the limit.

## Slice 2: Boundaries are enforced

Contract projects and namespaces are named `Modular.<Module>.IntegrationEvents`. Notifications stops referencing `Modular.Orders.Infrastructure`. Customers gets public types separate from its domain events. `Modular.Customers.Interfaces` is deleted. The rules that the old Orders module breaks wait for slice 6.

- [ ] A test project with ArchUnitNET and the `.csproj` test runs in `build-and-test`.
- [ ] A forbidden project reference fails the build, also when no code uses it.
- [ ] Every rule in section 2 is either tested or named in this slice's pull request as waiting for slice 6, with nothing marked as an exception in the tests.
- [ ] The existing tests pass.

## Slice 3: Messages are not lost silently

Confirms, stable ids, ordered outbox saved per message, pauses between attempts, failed events recorded, the inbox keyed by message id, one `CustomerChanged` with a version, job intervals as a setting, and the async daemon with stored correlation ids in Warehouse.

- [ ] The same shipment message delivered twice leaves one inbox row.
- [ ] A customer change that arrives before the customer creates the copy; an older version changes nothing.
- [ ] An event without a mapping is recorded as failed, and the next one is published.
- [ ] With the broker stopped nothing is skipped, and everything is published after it returns.
- [ ] A message that always fails reaches the dead-letter queue after five attempts, with a log entry and a metric.
- [ ] A stock change in Warehouse is published, and its trace links to the request.

## Slice 4: Browse the shop

Product list, page, search, images and labels in the storefront. The console moves to `/console` and gets real product and stock lists. `ProductChanged` replaces `ProductCreatedIntegrationEvent`. Seed data. Until slice 6 nothing is reserved, so available equals on hand, and the old Orders module takes its product copy from `ProductChanged`. The old Orders endpoints keep their format. Developers clear the local Postgres volume once, because old SKUs may break the new rule and seeding needs empty modules.

- [ ] A fresh start shows 24 products with images and labels on two pages, without signing in.
- [ ] The storefront also works with Keycloak stopped, and lists products when labels cannot be loaded.
- [ ] The public API never returns a stock quantity.
- [ ] An operator edits a product that is filled in with its current values. A second operator who read the old version gets 409.
- [ ] A changed name or price reaches the copies in Orders and Warehouse.
- [ ] A duplicate SKU gives 409, and a file that is not an image is refused.
- [ ] Scenario 5 passes.

## Slice 5: Cart, account and address

The cart, registration, `/api/my/profile`, and the address step of checkout. "Place order" appears in slice 6; until then the page says that ordering is not open yet. The console shows customers read only. The ownerless `GET /api/customers/id` and the create and edit endpoints are deleted before registration is turned on. The migration deletes existing customers and their copies in Notifications, because they belong to no account.

- [ ] A new shopper registers from checkout and returns to it with the cart intact.
- [ ] Saving the address twice at the same time leaves one customer with the id from the token.
- [ ] A shopper cannot read any customer but themselves.
- [ ] A person who registers again after the realm is recreated can save their details with the same email.
- [ ] The cart survives a reload and sign-in, follows other tabs, and is empty after sign-out. Unit tests cover these rules.
- [ ] The shopper permissions are tested over HTTP. Scenario 4 passes.

## Slice 6: Place an order

Orders is replaced: Marten store, five events, `OrderView`, subscription, deadline job. Warehouse gets reservations and drops EF Core. The storefront places orders and shows them; the console lists and cancels them. The old Orders endpoints, `OrderDbContext`, the numeric product id, the order screens in the console, shipping by SKU and the old `ProcessPayment` path are deleted. Every developer clears the local Postgres and RabbitMQ volumes once. Payment does not exist yet, so an order that is not canceled expires after 30 minutes.

- [ ] An order for available products reaches `AwaitingPayment`, and available goes down by its quantities.
- [ ] If one item is missing, nothing is reserved, the order is `Canceled` with the missing items, and the cart is unchanged.
- [ ] Two orders for the last piece: exactly one gets it.
- [ ] A changed price gives 409 with the new prices and places nothing. The total counts quantities.
- [ ] The same order id sent twice gives one order.
- [ ] After the deadline the order is `PaymentExpired` and the stock is available again.
- [ ] A cancellation that reaches Warehouse before the request to reserve leaves nothing reserved.
- [ ] A write-off below the reserved quantity is refused and names the orders.
- [ ] Someone else's order gives 404 on every `/api/my/orders` route.
- [ ] All rules from section 2 are now tested. Scenario 3 passes.

## Slice 7: Pay with the fake gateway

`Stripe.net` goes to 53.3.0 first. Payments gets its schema, outbox, retry job, refunds and the fake gateway behind the same code that will serve the webhook. The storefront gets the payment part of the order page; the console shows payments and failed refunds. The host accepts only `Fake` until slice 10.

- [ ] Paying makes the order `Paid`. Declining keeps it in `AwaitingPayment`, and a second attempt can succeed.
- [ ] Canceling an unpaid order makes a later payment impossible.
- [ ] Canceling a paid order refunds the full amount once, also when the message arrives twice.
- [ ] A payment that meets the deadline ends either `Paid`, or `Canceled` and refunded.
- [ ] With the gateway unavailable the refund waits and is done later, and nothing reaches the dead-letter queue.
- [ ] A failed refund is visible in the console, also when it was completed before.
- [ ] The host does not start with `Fake` in Production. Scenario 2 passes.

## Slice 8: Ship

The queue of paid orders, the shipment, and stock leaving the warehouse. `order.id` on every span and log entry about an order.

- [ ] The console opens on paid orders, oldest first, and one click ships one.
- [ ] On hand and reserved go down by the shipped quantities, once, also when the message arrives twice.
- [ ] When cancel and ship arrive together, one succeeds and the other gets 409 and sees the current state.
- [ ] An HTTP test takes one order from placed to shipped through all modules, and checks `order.id` and the links between traces.
- [ ] Scenario 1 passes without its emails.

## Slice 9: Emails

Mailpit in the AppHost, an SMTP sender in place of the stubs, the four emails.

- [ ] Each of the four events sends its email once, also when the message arrives twice.
- [ ] An email for a customer whose copy arrives later is sent after it arrives.
- [ ] With SMTP down the email waits and is sent later. After 24 hours it is marked as failed and logged.
- [ ] Scenario 1 passes completely.

## Slice 10: Real cards

The Payment Element, the signed webhook and the Stripe gateway, with instructions for `stripe listen`. `docs/frontend-prd.md` is deleted, because it describes an API that no longer exists.

- [ ] A test signs webhook payloads: a good one is processed, a repeated one changes nothing, a bad signature gives 400, an unknown PaymentIntent gives 200 and a warning.
- [ ] By hand, with test keys: success, decline, 3-D Secure, refund completed, and refund failed afterwards. The checklist is in the repository and its result in the pull request.
- [ ] A reload while the payment is being confirmed does not offer to pay again.
- [ ] Without Stripe keys everything still works with the fake gateway.

# Defects in today's code

None is repaired in the old Orders module, because slice 6 replaces it.

| Defect | Slice |
|---|---|
| Sign-in needs manual Keycloak setup | 1 |
| Sign-out leads to a page that does not exist | 1 |
| The client is not built in CI | 1 |
| Notifications references `Modular.Orders.Infrastructure` | 2 |
| Published messages can be lost; retries have no pause; outbox jobs save once per batch | 3 |
| A repeated shipment message sends a second email; a change for an unknown customer is lost | 3 |
| The Warehouse subscription never runs, and its trace link is not stored | 3 |
| No read endpoints for products and stock; a changed product raises no event | 4 |
| A duplicate SKU gives 500; creating accepts a price of zero | 4 |
| Any signed-in user can read any customer | 5 |
| Orders writes no outbox rows and its job is not registered | 6, disappears |
| The client decides the price and the customer of an order; no ownership check | 6, disappears |
| The order total ignores quantities, and increasing a quantity adds too much | 6, disappears |
| No read endpoints for orders | 6, disappears |
| `ShipProduct` and `PaymentFailedIntegrationEvent` have no consumer; `ProductShipped` has no order id | 6, disappears |
| A repeated payment message can charge twice; a payment waiting for 3-D Secure counts as paid | 6, disappears |
| The email sender is a stub | 9 |

# Not confirmed yet

No decision is open. These assumptions were made from documentation and are tested by the slice named:

- The Aspire stack starts and a sign-in completes on a GitHub runner, within the time limit (slice 1).
- Keycloak 26.6 imports the export made with 26.3.5 (slice 1).
- Two Marten stores with a daemon each behave with RabbitMQ as they did in the research, which ran without it (slices 3 and 6).
- `Stripe.net` 53.3.0 and the Payment Element work with .NET 10 and Angular 22 (slices 7 and 10).
