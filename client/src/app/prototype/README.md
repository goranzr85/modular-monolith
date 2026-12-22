# Prototype: storefront (issue #18)

Throwaway. Do not merge. It runs without Keycloak, the API or Docker; everything is in memory except the cart.

    cd client
    npm ci
    npm start

Open `http://localhost:4200/prototype?variant=A`. The bar at the bottom switches the variant (also with the arrow
keys) and the scenario: normal, out of stock, price change, slow. "operator" shows the console link, "state" shows
the raw state.

- **A, separate pages**: chosen.
- **B, one screen**: the pane on the right turns from cart into checkout, payment and status.
- **C, order sheet**: a dense table with quantities, then one long checkout page.

The reasons are in the resolution of issue #18.
