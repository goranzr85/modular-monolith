# Use the Keycloak user id as the customer id

A customer's id is the `sub` claim of their Keycloak token. Orders and Payments store that id, so each of them can check that an order belongs to the caller with nothing but the token. Modules may not call each other, and this way none of them needs a copy of who is who.

## Considered Options

- **An id of our own, with a unique column for the Keycloak user.** Rejected: only Customers would know the link, so Orders and Payments would each have to keep a copy of it, fed by messages. A shopper who has just registered could then be refused until the copy arrives.
- **Our own id written back into Keycloak as a token claim.** Rejected: Customers would need admin rights in Keycloak, and the shopper a new token in the middle of checkout.
- **Linking by email.** Rejected: email addresses are not verified, so anyone could take over another person's record.

## Consequences

- Customers and their orders are tied to one Keycloak realm. A person who registers again in a recreated realm is a new customer, and their old orders stay with the old id.
- Test users need fixed ids in the realm export.
- Moving to another identity provider means keeping the old ids there, or rewriting them in Customers, in Payments and in stored order events, which are never changed otherwise.
