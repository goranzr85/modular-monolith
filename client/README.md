# Storefront and operator console

One Angular app with two parts: the public storefront (`/`, `/products/:sku`, `/cart`, `/checkout`)
and the operator console under `/console`. The API it calls is described in
[`docs/spec.md`](../docs/spec.md) section 8; [`docs/frontend-prd.md`](../docs/frontend-prd.md)
is older and no longer matches the product and stock endpoints.

## Stack

- Angular 22, standalone components only, zoneless change detection
- Signals for all local/component state
- Tailwind CSS v4 (CSS-first config in `src/styles.css`), light/dark via a
  `ThemeService` that toggles a class on `<html>` and persists to `localStorage`
- `keycloak-angular` / `keycloak-js` for auth — this backend has no login
  endpoint of its own; the API's `resource_access.eshop-public.roles` claim
  *is* the permission model, and this app reads the same claim client-side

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
                    warehouse), each lazy-loaded via its own *.routes.ts, plus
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
listed, without labels (`SILENT_ERRORS` keeps the failure from showing a toast).

## Cart and checkout

`CartService` keeps the cart in `localStorage` (SKU, quantity and the price last
seen). It survives a reload and sign-in, follows other tabs through `storage`
events, and only `AuthService.logout()` empties it; an expired session does not.
`CartContents` joins it with today's names and prices from the catalog and
points out changed prices and products that are gone.

`/checkout` needs `customer:own`. It reads and saves `/api/my/profile`; 404 means
that nothing was saved yet. The email comes from the token and is only shown.
Placing the order comes with slice 6.

## Notable constraints inherited from the backend

- **No read endpoints for orders.** The Orders screens keep in-memory
  "workspace" state for orders created this session
  (`features/orders/data/orders-workspace.store.ts`).
- **Customers are read only in the console.** Only shoppers change their details.
- **Validation errors are single-message.** Every form shows the server's one
  `detail` string in a banner, on top of client-side field validation.
