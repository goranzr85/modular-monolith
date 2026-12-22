# Charge at once, with one PaymentIntent per order

A customer is charged as soon as they pay, not when an operator ships the order, and an order canceled after that is refunded in full. We use Stripe's Payment Intents API with one PaymentIntent per order. The browser confirms it, and only a Stripe webhook marks the payment as paid.

## Considered Options

- **Authorize the card now and capture at shipping.** Rejected: an online authorization typically lasts 7 days, so an order that waits longer would lose its money, and capturing could fail at the moment of shipping. The order would need another state for that.
- **Checkout Sessions, which Stripe recommends for most new integrations.** Rejected: a session has its own state and expiry, next to the payment deadline that the order already has.
- **Confirm on the server while consuming a message.** Rejected: the bank may ask the customer to authenticate, and the customer is not there to answer.
- **A new PaymentIntent for every attempt.** Rejected: two of them could both succeed. One PaymentIntent can be retried after a declined card and succeeds only once.

## Consequences

- Every cancellation of a paid order is a refund, and Stripe keeps its original processing fee.
- A refund can fail even after it looked successful, and then has to be settled outside the application.
- Without webhooks no order is ever paid. Local work against real Stripe needs the Stripe CLI to forward them.
