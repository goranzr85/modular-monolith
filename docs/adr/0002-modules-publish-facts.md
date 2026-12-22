# Modules publish facts, and ProcessPayment is the only command

Orders, Warehouse and Payments tell each other what has happened, and each module decides what that means for it. Warehouse reserves stock because it sees `OrderPlaced`, not because Orders asks it to. The one exception is `ProcessPayment`: taking money is something Orders must ask for, with an amount, each time the customer tries to pay.

| Message | From | To | Effect |
|---|---|---|---|
| `OrderPlaced` | Orders | Warehouse | Reserves stock for the whole order or for none of it |
| `StockReserved` | Warehouse | Orders | The order awaits payment and the payment deadline starts |
| `StockReservationFailed` | Warehouse | Orders | The order is canceled as out of stock |
| `AvailableStockChanged` | Warehouse | Orders | Updates the available quantity that shoppers see |
| `ProcessPayment` | Orders | Payments | Charges the customer |
| `PaymentProcessed` | Payments | Orders | The order is paid |
| `PaymentFailed` | Payments | Orders | The order still awaits payment, and the customer may retry until the deadline |
| `PaymentRefunded` | Payments | Notifications | Tells the customer that the money was returned |
| `OrderShipped` | Orders | Warehouse, Notifications | Closes the reservation, lowers the quantity on hand and notifies the customer |
| `OrderCanceled` | Orders | Warehouse, Payments, Notifications | Releases the reservation, refunds a paid order and notifies the customer |

## Considered Options

- **A `ReserveStock` command from Orders to Warehouse.** Rejected: it would be a second contract sent at the same moment as `OrderPlaced`, with the same content.
- **Stock messages that carry the change in quantity.** Rejected: one lost or repeated message would leave the copy in Orders wrong for good. `AvailableStockChanged` carries the current available quantity and a version, and a consumer ignores any version that is not newer than the one it has.

## Consequences

- Warehouse depends on the contracts of Orders, and it alone knows that a placed order means a reservation.
- Messages can arrive more than once, so every consumer must tolerate duplicates. The key is the order id, or the payment id for a payment attempt.
- Messages can arrive out of order. Warehouse remembers a cancellation that arrives before `OrderPlaced` and then reserves nothing.
- Payments remembers cancellations too, and refunds a charge that succeeds after the order was canceled.
- Orders no longer consumes its own events through RabbitMQ.
- The available quantity in Orders is only informative and can be out of date. Warehouse decides, so an order can be placed and then canceled at once as out of stock.
- Orders does not hear about refunds, because a refund belongs to the payment and is not a state of the order. The operator console can only show one by reading it from Payments.
- The cancellation notice promises nothing about money, because Orders does not know of a charge that succeeds late. The customer hears about the refund separately.
- Payments retries a failed refund. When the retries run out, it marks the refund as failed and logs an error, and no message is sent.
