# One payment attempt at a time, and the deadline does not wait for it

Orders gives every payment attempt its own payment id, records the attempt in the order's stream and allows only one attempt in progress per order. The payment id travels in `ProcessPayment` and in both replies, and is also the idempotency key at Stripe, so a repeated message never charges twice. After a failed attempt the customer may try again with a new payment id.

The payment deadline applies even while an attempt is in progress. When it passes, the order is canceled, and if the charge succeeds after all, Payments refunds it.

## Considered Options

- **Let the deadline wait for an attempt in progress.** Rejected: a lost reply would hold the reservation forever, unless we added a second deadline.
- **Use the order id as the idempotency key.** Rejected: Stripe would answer a retry after a declined card with the first result.

## Consequences

- A customer who pays in the last seconds can be charged and then refunded.
- A second attempt while one is in progress is refused with a conflict.
- If a reply is lost, the customer cannot try again and the order ends at its deadline.
- Payments needs its own database schema, for payments by payment id and for canceled orders. It uses EF Core and an outbox, like Catalog.
