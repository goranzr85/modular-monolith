# Paying with real Stripe test cards

The shop uses the fake gateway by default and needs no Stripe account. This page switches a local run to Stripe in test mode. Use test keys only (`sk_test_`, `pk_test_`), and never type a real card number.

## Setup, once

1. Install the [Stripe CLI](https://docs.stripe.com/stripe-cli/install) and run `stripe login`.
2. Copy the two test keys from the Stripe Dashboard (Developers, API keys).
3. Print the webhook signing secret with `stripe listen --print-secret`. It stays the same across restarts.
4. Store all three in the user secrets of the AppHost, from the root of the repository:

   ```bash
   dotnet user-secrets --project src/modular-monolith.AppHost set stripe-secret-key sk_test_...
   dotnet user-secrets --project src/modular-monolith.AppHost set stripe-publishable-key pk_test_...
   dotnet user-secrets --project src/modular-monolith.AppHost set stripe-webhook-secret whsec_...
   ```

## Every run

1. Start the system with Stripe:

   ```bash
   dotnet run --project src/modular-monolith.AppHost -- --Payments:Gateway=Stripe
   ```

   Without the switch the fake gateway is used, also when the keys are stored.

2. Forward the webhooks in a second terminal:

   ```bash
   stripe listen --latest --events payment_intent.succeeded,payment_intent.payment_failed,refund.created,refund.updated,refund.failed --forward-to https://localhost:7089/api/payments/webhook
   ```

   Use the HTTPS address, because Stripe treats a redirect as a failed delivery. Add `--skip-verify` if the CLI does not trust the development certificate.

Only a webhook marks an order as paid. Without `stripe listen` the page stays at "Confirming your payment", the order expires after 30 minutes, and the money is then refunded.

Finish or cancel open orders before you switch the gateway. A payment that was started at one gateway is unknown to the other: its cancellation or refund is repeated without success against Stripe.

## Without Aspire

The API reads `Payments:Gateway` (`Fake` or `Stripe`), `Stripe:SecretKey`, `Stripe:PublishableKey` and `Stripe:WebhookSecret`. With `Stripe` it does not start when one of them is missing. In Production `Fake` is refused. A deployed shop registers `/api/payments/webhook` in the Stripe Dashboard for the five events above and uses the signing secret of that endpoint.

## Checklist by hand

Stripe does not allow automated tests of its card form, so a person checks it. Use any future expiry date, any three digits as CVC and any postal code. Copy the list into the pull request and write down the result.

| # | Card | Do | Expect |
|---|---|---|---|
| 1 | 4242 4242 4242 4242 | Pay an order | "Confirming your payment", then the order is `Paid` |
| 2 | 4000 0000 0000 0002, then 4242 4242 4242 4242 | Pay, then pay again in the same form | The decline is shown and the order still waits; the second card pays it |
| 3 | 4000 0027 6000 3184 | Pay and approve 3-D Secure | The order is `Paid` |
| 4 | 4000 0027 6000 3184 | Pay and fail 3-D Secure | An error is shown, and the shopper can try again |
| 5 | 4242 4242 4242 4242 | Stop `stripe listen`, pay, reload the page | "Confirming your payment" and no card form. Start `stripe listen` and send the event again with `stripe events resend <event id>`: the order is `Paid` |
| 6 | 4000 0000 0000 7726 | Pay, then cancel the order as `operator` | The refund is pending, then completed, and the full amount is in the Dashboard |
| 7 | 4000 0000 0000 5126 | Pay, then cancel the order as `operator` | The refund is completed, then failed, and it is listed under "Failed refunds" in the console |
| 8 | none | Open the card form of an order, cancel the order | The PaymentIntent is canceled in the Dashboard |
