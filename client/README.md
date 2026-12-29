# Storefront and operator console

One Angular app with two parts: the public storefront (`/`, `/products/:sku`, `/cart`, `/checkout`,
`/orders`, `/orders/:id`)
and the operator console under `/console`. The API it calls is described in
[`docs/spec.md`](../docs/spec.md) section 8.

## Stack

- Angular 22, standalone components only, zoneless change detection
- Signals for all local/component state
- Tailwind CSS v4 (CSS-first config in `src/styles.css`), light/dark via a
  `ThemeService` that toggles a class on `<html>` and persists to `localStorage`
- `keycloak-angular` / `keycloak-js` for auth — this backend has no login
  endpoint of its own; the API's `resource_access.eshop-public.roles` claim
  _is_ the permission model, and this app reads the same claim client-side

## Signing in

The realm export at `../src/modular-monolith.AppHost/keycloak-config/eshop-realm-export.json`
holds the redirect URI for port 4200, the permission roles and two users, so
no setup in the Keycloak admin pages is needed. Sign in as `operator`
(password `operator`) for the console, or `shopper` (password `shopper`) to
check out. New shoppers register through the link on Keycloak's sign-in page.

## Running

```bash
npm install
npm start          # ng serve, http://localhost:4200
```

Requires the backend (`Modular.WebApi`) and Keycloak running — easiest via
the AppHost: `dotnet run --project ../../modular-monolith/src/modular-monolith.AppHost`
(adjust the path to wherever you have the backend repo checked out; this
frontend lives in its own worktree/branch).

`src/environments/environment.development.ts` points at `https://localhost:7089/api`
and `http://localhost:8080` for Keycloak — update if your local ports differ.

```bash
npm run build       # production build, output in dist/client
npm test            # Vitest unit tests (-- --watch=false for one run)
npm run lint        # ESLint, templates included; CI runs it too
npm run format      # format with Prettier; CI runs format:check
```

## Architecture

```
src/app/
  core/            Singletons: auth (AuthService, permissions), guards,
                    HTTP interceptors, cross-cutting services (theme, toasts),
                    shared models (ProblemDetails)
  shared/          Reusable, dumb UI: skeleton loaders, buttons, form-field +
                    inline validation, banners, toasts, pagination — plus
                    validators and the *appHasPermission directive
  layout/          App chrome: storefront header, console shell with
                    permission-filtered nav
  features/        One folder per backend module (catalog, customers, orders,
                    payments, warehouse), each lazy-loaded via its own *.routes.ts, plus
                    storefront (public pages), with
                    a data/ subfolder for the HTTP service + request/response
                    models specific to that feature
  pages/           Top-level pages that aren't tied to one feature (home,
                    forbidden, not-found)
```

Every feature route is lazy-loaded (`loadChildren`) and gated by the
functional `authGuard`, which checks both authentication and an optional
`data: { permission }` on the route — see `core/guards/auth.guard.ts`.

## Signing in and public pages

The storefront does not wait for Keycloak: `KeycloakSession` starts it in the
background, and only a return from the sign-in page and `authGuard` wait for
it. Browsing therefore works with Keycloak stopped.

Stock labels come from a second request. When it fails, products are still
listed, without labels (`SILENT_ERRORS` keeps a 401 from sending the shopper to the sign-in page).

The component that made a request shows its error next to the action, with `extractErrorMessage`.
`errorInterceptor` handles only an expired session.

## Cart and checkout

`CartService` keeps the cart in `localStorage` (SKU, quantity and the price last
seen). It survives a reload and sign-in, follows other tabs through `storage`
events, and only `AuthService.logout()` empties it; an expired session does not.
`CartContents` joins it with today's names and prices from the catalog and
points out changed prices and products that are gone.

`/checkout` needs `customer:own`. It reads and saves `/api/my/profile`; 404 means
that nothing was saved yet. The email comes from the token and is only shown.

"Place order" saves the profile, then sends the order with the prices on the
screen. `PendingOrderService` creates the order id and keeps it in `localStorage`
until the outcome is known, so a second click, a reload or a lost answer gives one
order. A 409 with `prices` replaces the shown prices (`CartContents.useOrderPrices`)
and the shopper confirms again; one with `unknownSkus` marks those products.

## Orders of the shopper

`MyOrdersService.get` settles the pending order: once its stock was reserved, the
ordered quantities leave the cart, exactly once. An order that never got its stock
leaves the cart unchanged. The order page, the cart and checkout all read the pending
order, so closing the tab early does no harm. "Order again" raises the cart to the
ordered quantities instead of adding them up.

`/orders/:id` asks every 2 seconds, every 10 after half a minute, and not in a hidden
tab or once the order is shipped or canceled. The server decides when the time to pay
is up.

## Paying

`OrderPaymentComponent` is the payment part of the order page. It reads
`/api/my/payments/:id` until the payment is prepared. When the answer has a
`stripePublishableKey`, it shows `CardPaymentComponent`, otherwise "Pay" and "Decline" for
the fake gateway. The client has no Stripe setting of its own. The payment can be paid
before the order knows it. The page then says "Confirming your payment" and does not offer
to pay again, also after a reload. On a canceled order the component follows the refund
until it is completed or failed.

`CardPaymentComponent` asks for the client secret and reads the payment from Stripe before
it shows the card form. A payment that already succeeded there, but whose webhook has not
arrived yet, is reported as `confirmed` instead. `StripeService` loads Stripe.js only when
a card form is needed. Its release (10.x) belongs to that of `Stripe.net` (53.x), so
upgrade them together. The card form cannot be tested automatically; check it with the
list in [`docs/stripe.md`](../docs/stripe.md).

In the console the order shows its payment and refund, "Cancel and refund" cancels a
paid order, and `/console/refunds` lists failed refunds, with their count in the menu.

## Shipping

The console menu opens `/console/orders?state=Paid`, oldest first: the orders that wait
for a shipment. The filter lives in the address, and without `state` the list shows every
order, newest first. "View orders" on a customer adds `customerId` to the address. "Confirm shipment" on the order ships it with one click. When someone
canceled it first, the answer is 409 and the page loads the current state.

## Notable constraints inherited from the backend

- **Customers are read only in the console.** Only shoppers change their details.
- **Validation errors are single-message.** Every form shows the server's one
  `detail` string in a banner, on top of client-side field validation.
