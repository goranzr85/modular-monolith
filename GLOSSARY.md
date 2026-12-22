# Modular Shop

An online shop where customers order and pay for products, and operators ship them.

## Language

### People

**Shopper**:
Anyone browsing the storefront, with or without an account.
_Avoid_: Visitor, guest, user

**Customer**:
A person with an account, in whose name orders are placed.
_Avoid_: Client, buyer, user

**Operator**:
A member of staff who works in the operator console.
_Avoid_: Admin, employee, user

### Ordering

**Cart**:
The products a shopper intends to buy. It reserves nothing and guarantees no price.
_Avoid_: Basket, draft order, pending order

**Order**:
A customer's binding purchase, with its items, quantities and prices fixed when it is placed.
_Avoid_: Purchase, cart

**Place**:
To turn a cart into an order.
_Avoid_: Submit, create

**Shipment**:
The sending of a whole order, confirmed by an operator.
_Avoid_: Delivery, dispatch

### Stock

**On hand**:
The quantity of a product physically in the warehouse.
_Avoid_: Stock quantity, total

**Reservation**:
Stock set aside for one order until that order is shipped or canceled.
_Avoid_: Allocation, hold

**Available**:
The quantity on hand that is not reserved, and so can still be sold.
_Avoid_: Free stock, in stock

### Order states

**Placed**:
The customer has placed the order and its stock is being reserved.
_Avoid_: Pending, submitted

**Awaiting payment**:
Stock is reserved and the customer has until the payment deadline to pay.
_Avoid_: Pending, unpaid

**Paid**:
The money has been taken and the order waits for an operator to ship it.
_Avoid_: Confirmed, processed

**Shipped**:
An operator has confirmed the shipment. The order can no longer change.
_Avoid_: Delivered, completed

**Canceled**:
The order has ended without a shipment, for a recorded cancellation reason. It never becomes active again.
_Avoid_: Rejected, expired, failed

### Payment and cancellation

**Payment deadline**:
The moment by which an order must be paid, 30 minutes after its stock is reserved.
_Avoid_: Timeout, expiry

**Payment attempt**:
One try by a customer to pay for an order. An order has at most one in progress.
_Avoid_: Transaction, charge

**Cancellation reason**:
Why an order was canceled: out of stock, payment expired, canceled by customer, or canceled by operator.

**Refund**:
The return of the full amount paid for a canceled order. It belongs to the payment and is not a state of the order.
_Avoid_: Chargeback, return
