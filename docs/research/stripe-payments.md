# Stripe card entry, webhooks and refunds

Research for [issue #13](https://github.com/goranzr85/modular-monolith/issues/13). Sources read on 2026-12-22.
No Stripe API call was made: everything below comes from documentation and source code, not from a test run.

Labels: **[Doc]** is stated by the linked source. **[Code]** was read in this repository. **[Inferred]** is my
conclusion from those facts. This file lists facts, limits and options; it does not choose a design.

## Summary

1. **PaymentIntent flow.** The server always creates the PaymentIntent, because that needs the secret key. The
   standard Payment Element flow has the *browser* confirm it with `stripe.confirmPayment`, while the shopper is
   present. A variant lets the server confirm it with a ConfirmationToken made by the browser. Today's code, which
   creates and confirms while consuming a RabbitMQ message, does neither.
2. **Webhooks** are not technically mandatory, but Stripe says not to start fulfillment from the browser result, and
   calls polling "much less reliable". On localhost, `stripe listen` forwards events with no public URL.
3. **Authorize now, capture later** holds an online card payment for typically 7 days. If it is not captured in time,
   the hold is released and the PaymentIntent becomes `canceled`. Longer holds (up to 30 days) are conditional.
4. **Charge now, refund later** has no such short window, but Stripe keeps the original processing fee and a refund
   can fail after it was accepted. An uncaptured payment is canceled, not refunded, at no cost.
5. **Idempotency.** `Stripe.net` generates a new key per SDK call, so it protects its own retries but not a redelivered
   RabbitMQ message. The current code passes no key of its own.
6. **Declines and 3-D Secure** are both testable with documented test cards. Stripe.js shows the 3-D Secure challenge.
   The current code would report a payment that still needs 3-D Secure as successful.
7. **Versions.** The repo pins `Stripe.net` 52.3.0 (`dahlia`); 53.3.0 (`endive`) is current. Version 53 removes a
   property the code uses, and an event from the wrong release train makes `ConstructEvent` throw.

## 1. Versions

| Piece | Version | API / Stripe.js release | Source |
| --- | --- | --- | --- |
| `Stripe.net` pinned here | 52.3.0 | `2026-07-29.dahlia` | [Code] `Directory.Packages.props`; [ApiVersion.cs, v52.3.0](https://github.com/stripe/stripe-dotnet/blob/v52.3.0/src/Stripe.net/Constants/ApiVersion.cs) |
| `Stripe.net` latest stable | 53.3.0 (2026-12-17) | `2026-12-16.endive` | [ApiVersion.cs, v53.3.0](https://github.com/stripe/stripe-dotnet/blob/v53.3.0/src/Stripe.net/Constants/ApiVersion.cs), [changelog](https://github.com/stripe/stripe-dotnet/blob/master/CHANGELOG.md) |
| `@stripe/stripe-js` v9 | 9.17.0 | `dahlia` | [README](https://github.com/stripe/stripe-js#versioning), [npm](https://registry.npmjs.org/@stripe/stripe-js) |
| `@stripe/stripe-js` latest | 10.5.1 | `endive` | same |

- [Doc] Stripe recommends keeping Stripe.js and the server API on the same release train; gradual updates are safe.
  ([versioning policy](https://docs.stripe.com/sdks/stripejs-versioning))
  [Inferred] That pairs `Stripe.net` 52.x with `@stripe/stripe-js` 9.x, and 53.x with 10.x.
- [Doc] 53.0.0 removes `PaymentMethodTypes` from `PaymentIntentCreateOptions`, drops .NET 6 and adds a `net10.0`
  target. ([changelog, 53.0.0](https://github.com/stripe/stripe-dotnet/blob/v53.0.0/CHANGELOG.md))
  [Code] `StripePaymentGatewayClient` sets `PaymentMethodTypes = ["card"]`, so it will not compile on 53.
  `AllowedPaymentMethodTypes` exists in both
  [52.3.0](https://github.com/stripe/stripe-dotnet/blob/v52.3.0/src/Stripe.net/Services/PaymentIntents/PaymentIntentCreateOptions.cs)
  and [53.3.0](https://github.com/stripe/stripe-dotnet/blob/v53.3.0/src/Stripe.net/Services/PaymentIntents/PaymentIntentCreateOptions.cs).

## 2. PaymentIntent flow

### Who does what

| Option | Creates | Confirms | When the PaymentIntent is created |
| --- | --- | --- | --- |
| A. Intent first | Server | Browser, `stripe.confirmPayment` | Before the Payment Element is shown |
| B. Deferred intent | Server | Browser, `stripe.confirmPayment` | When the shopper submits the form |
| C. Finalize on the server | Server | Server, with a ConfirmationToken | When the shopper submits; create and confirm can be one request |
| D. Checkout Sessions with Elements | Server creates a Checkout Session | Browser, `checkout.confirm()` | Managed by the session |

Sources, all [Doc]: A [intent first](https://docs.stripe.com/payments/accept-a-payment.md?payment-ui=elements&api-integration=paymentintents),
B [deferred intent](https://docs.stripe.com/payments/accept-a-payment-deferred?platform=web&type=payment),
C [finalize on the server](https://docs.stripe.com/payments/finalize-payments-on-the-server?platform=web&type=payment),
D [comparison](https://docs.stripe.com/payments/checkout-sessions-and-payment-intents-comparison).

- **A.** The server returns the `client_secret`, the browser creates Elements with it. Stripe recommends creating the
  intent as soon as the amount is known, updating the amount if the cart changes, and reusing the same intent when a
  checkout resumes. ([Payment Intents](https://docs.stripe.com/payments/payment-intents))
- **B.** Elements starts with `mode`, `amount` and `currency`. On submit: `elements.submit()`, then ask the server for
  an intent, then `confirmPayment({ elements, clientSecret, ... })`.
- **C.** On submit: `elements.submit()`, `stripe.createConfirmationToken()`, send its id to the server. If the server
  gets `requires_action`, the browser must call `stripe.handleNextAction({ clientSecret })`. An unused
  ConfirmationToken expires after 12 hours, and Stripe says to use it immediately.
- **D.** Stripe recommends this over the Payment Intents API for most new integrations, because it needs less code.
  A session expires after 24 hours; a PaymentIntent has no automatic expiration. This ticket and the map assume the
  Payment Element, which works with either API.

### Facts that apply to A, B and C

- [Doc] The amount must be decided on the server, to stop shoppers choosing their own price.
  ([finalize on the server](https://docs.stripe.com/payments/finalize-payments-on-the-server?platform=web&type=payment#submit-payment))
  [Doc] It is an integer in the smallest currency unit, with a minimum of 0.50 USD or equivalent.
  ([create](https://docs.stripe.com/api/payment_intents/create))
- [Doc] Do not store, log or put the `client_secret` in URLs, or show it to anyone but the customer.
  ([object](https://docs.stripe.com/api/payment_intents/object#payment_intent_object-client_secret))
- [Doc] By default `confirmPayment` redirects to `return_url` after success. With `redirect: "if_required"` it only
  redirects for redirect-based methods, and otherwise resolves with `{ paymentIntent }` in the page.
  ([confirmPayment](https://docs.stripe.com/js/payment_intents/confirm_payment))
- [Doc] States: `requires_payment_method` → (`requires_action`) → `succeeded`, or `requires_capture` with manual
  capture. A decline returns the intent to `requires_payment_method`, so it can be retried. Too many confirmations can
  move it to `canceled`; the limit is described only as "variable".
  ([lifecycle](https://docs.stripe.com/payments/paymentintents/lifecycle),
  [confirm](https://docs.stripe.com/api/payment_intents/confirm))
- [Doc] Payment methods come from Dashboard settings unless restricted with `allowed_payment_method_types`.
  ([create](https://docs.stripe.com/api/payment_intents/create))

### Angular

- I found no official Stripe package or guide for Angular. Stripe documents plain JavaScript and React.
- [Doc] `@stripe/stripe-js` provides `loadStripe(publishableKey)` and TypeScript types. Stripe.js itself must come from
  `https://js.stripe.com`, never from a bundle. Importing the package adds the script tag at once;
  `@stripe/stripe-js/pure` delays that until `loadStripe` is called. Stripe suggests loading it on every page for fraud
  detection. ([README](https://github.com/stripe/stripe-js))
- [Doc] Create and share one `Stripe` instance. ([initializing](https://docs.stripe.com/js/initializing))
- [Inferred] A component would call `elements.create('payment').mount(element)` once its host element exists and
  destroy it on teardown. The *publishable* key could sit in `environment*.ts`; the secret key must not.
- [Doc] Test integrations may use plain HTTP; live ones need HTTPS.
  ([deferred intent](https://docs.stripe.com/payments/accept-a-payment-deferred?platform=web&type=payment))
- [Doc] With a Content Security Policy, allow `js.stripe.com`, `*.js.stripe.com`, `hooks.stripe.com` and
  `api.stripe.com`. ([security guide](https://docs.stripe.com/security/guide#content-security-policy))
  [Code] `client/src/index.html` sets no policy today.

### How this differs from the current code

- [Code] `ProcessPaymentHandler` → `StripePaymentGatewayClient.ChargeAsync` creates and confirms in one call
  (`Confirm = true`) with `pm_card_visa`, or `pm_card_visa_chargeDeclined` at 1000 and above.
- [Code] `ProcessPayment(OrderId, CustomerId, TotalAmount)` carries no payment method, token or PaymentIntent id, and
  Payments stores nothing.
- [Inferred] In A and B the browser needs a `client_secret` over HTTP, and the outcome arrives by webhook, so the
  message handler no longer performs the charge. In C the message could carry a ConfirmationToken id, but a
  3-D Secure challenge would still have to travel back to a waiting browser.
- [Inferred] Capture, cancel and refund all need the PaymentIntent id later, so some module must persist it. The code
  only logs it today.

## 3. Webhooks

### Are they required?

- [Doc] Stripe calls webhooks a best practice, not a technical requirement, for a PaymentIntent. It says not to handle
  fulfillment in the browser, because the customer can leave the page after paying.
  ([status updates](https://docs.stripe.com/payments/payment-intents/verifying-status#webhooks))
- [Doc] It also warns that a malicious client could manipulate the browser result.
  ([intent first](https://docs.stripe.com/payments/accept-a-payment.md?payment-ui=elements&api-integration=paymentintents))
- [Doc] Polling the PaymentIntent is possible, but "much less reliable" and subject to rate limits.
  ([status updates](https://docs.stripe.com/payments/payment-intents/verifying-status#webhooks))
- [Inferred] For cards only, the server could retrieve the intent after the browser reports success. That misses a
  shopper who closes the tab, unless something also polls. An expired authorization or a late refund failure also
  happens with no browser present.

### Relevant events

| Event | Meaning |
| --- | --- |
| `payment_intent.succeeded` | Payment completed (after capture, with manual capture) |
| `payment_intent.payment_failed` | An attempt failed; the intent can still be retried |
| `payment_intent.amount_capturable_updated` | Authorized, funds can be captured |
| `payment_intent.canceled` | Canceled, by you or by Stripe |
| `charge.expired` | An uncaptured charge expired |
| `refund.created`, `refund.updated`, `refund.failed` | Refund lifecycle |

[Doc] [Event types](https://docs.stripe.com/api/events/types).
[Inferred] `payment_failed` is not a final order outcome in A or B: the shopper may try another card on the same intent.

### Receiving them on localhost

[Doc] ([webhooks](https://docs.stripe.com/webhooks#local-listener), [`stripe listen`](https://docs.stripe.com/cli/listen))

1. Install the Stripe CLI and run `stripe login`.
2. Run `stripe listen --events <list> --forward-to <url>`. `--forward-to` now needs `--events`, `--all-snapshot` or
   `--all-thin`, otherwise the command exits with an error.
3. Use the `whsec_...` secret it prints. It stays the same across restarts. No Dashboard endpoint is needed.
4. `stripe trigger payment_intent.succeeded` sends a sample event.

A tunnel such as ngrok with a registered endpoint is the documented alternative.

- [Code] The API listens on `https://localhost:7089` and `http://localhost:5032`, and calls `UseHttpsRedirection()`.
  [Doc] Stripe treats a redirect response as a failed delivery. ([webhooks](https://docs.stripe.com/webhooks#fix-http-status-codes))
  [Inferred] So forward to the HTTPS port. `--skip-verify` skips certificate checks if the CLI rejects the dev certificate.
- `CommunityToolkit.Aspire.Hosting.Stripe` runs `stripe listen` as an Aspire resource and passes the signing secret to
  the API. It is a community package, not from Stripe or the core Aspire packages. Versions 13.4.0 and later exist; the
  repo uses Aspire 13.4.6. ([README](https://github.com/CommunityToolkit/Aspire/tree/main/src/CommunityToolkit.Aspire.Hosting.Stripe),
  [NuGet](https://www.nuget.org/packages/CommunityToolkit.Aspire.Hosting.Stripe))
  Its README says the CLI must be installed, while its source sets a container image, and it says events are
  optional, while the current CLI requires a selection. I did not run it.

### Handler rules

- [Doc] Verify the `Stripe-Signature` header against the *raw* body, return `2xx` quickly, and process asynchronously.
  ([webhooks](https://docs.stripe.com/webhooks)) In .NET: `EventUtility.ConstructEvent(json, header, secret)`, with a
  300-second default tolerance. ([EventUtility.cs](https://github.com/stripe/stripe-dotnet/blob/v52.3.0/src/Stripe.net/Services/Events/EventUtility.cs))
- [Doc] Events can arrive twice and out of order. De-duplicate by event id, and do not order by `created`.
- [Doc] Live mode retries for up to three days; a sandbox retries three times over a few hours.
- [Inferred] The endpoint cannot use the Keycloak policy other endpoints use. The signature is its authentication.
- [Doc] Unit tests can sign a payload with `EventUtility.GenerateSignatureHeader`, added in 52.3.0.
  ([changelog](https://github.com/stripe/stripe-dotnet/blob/v52.3.0/CHANGELOG.md))

**Version trap.** [Doc] `ConstructEvent` throws by default when the event's release train differs from the SDK's
([EventUtility.cs](https://github.com/stripe/stripe-dotnet/blob/v52.3.0/src/Stripe.net/Services/Events/EventUtility.cs)).
`stripe listen` sends events in the account's default API version, or in the latest one with `--latest`
([CLI](https://docs.stripe.com/cli/listen)). [Inferred] With 52.3.0, an account that defaults to `endive` would make every
forwarded event throw. Ways out: upgrade to 53.x, pass `throwOnApiVersionMismatch: false` (the SDK warns that objects may
be misread), or use thin events. I do not know the account's default version; Workbench shows it.

**Snapshot or thin events.** [Doc] Stripe recommends thin events for new integrations: unversioned, carrying only an id,
so the handler fetches the current object. ([how events work](https://docs.stripe.com/events/how-events-work))
Typed classes for `v1.payment_intent.*` notifications exist in the
[53.3.0 source](https://github.com/stripe/stripe-dotnet/tree/v53.3.0) but not in the
[52.3.0 source](https://github.com/stripe/stripe-dotnet/tree/v52.3.0).

## 4. Authorize and capture later, or charge and refund later

### Comparison

| | Authorize now, capture at shipping | Charge now, refund on cancellation |
| --- | --- | --- |
| Setting | `capture_method=manual` | Default (`automatic_async`) |
| Status after the shopper pays | `requires_capture` | `succeeded` |
| Shipping confirmed | Capture; can fail if expired | No Stripe call |
| Canceled before shipping | Cancel the PaymentIntent; it cannot be refunded | Create a refund |
| Cost of canceling | None | May incur a fee; original processing fees are not returned |
| Time limit | Typically 7 days, then the hold is released | No short limit found in the pages read |
| Shopper sees | A hold that disappears | Charge, then a credit in about 5-10 business days; an early refund may show as a reversal |
| Success event | `amount_capturable_updated`, later `succeeded` | `succeeded` |
| Payment methods | Only those that support it; cards do | All |

[Doc] [Place a hold](https://docs.stripe.com/payments/place-a-hold-on-a-payment-method),
[refund and cancel](https://docs.stripe.com/refunds).

### How long an authorization lasts

[Doc] Online, customer-initiated card payments: **7 days** for Visa, Mastercard, American Express and Discover.
Merchant-initiated Visa payments: 5 days (exactly 4 days 18 hours). JPY payments on accounts in Japan: up to 30 days.
([validity windows](https://docs.stripe.com/payments/place-a-hold-on-a-payment-method#authorization-validity-windows))

- [Doc] The exact deadline is `payment_method_details.card.capture_before` on the charge.
- [Doc] After expiry the funds are released and the PaymentIntent becomes `canceled`, with `cancellation_reason`
  `expired` ([changelog](https://docs.stripe.com/changelog/basil/2025-03-31/remove-refund-from-partial-capture-and-payment-cancellation-flow)).
  A late capture fails with `charge_expired_for_capture` ([error codes](https://docs.stripe.com/error-codes)).
- [Doc] Capture is normally allowed once. A partial capture releases the rest.
- [Doc] **Extended authorization**, up to 30 days: request it with
  `payment_method_options[card][request_extended_authorization]=if_available`. It depends on network and merchant
  category, is offered on IC+ pricing (others must ask support), and Visa adds 0.08% in most categories.
  ([extended authorization](https://docs.stripe.com/payments/extended-authorization?platform=web&ui=elements))
- [Doc] **Automatic delayed capture** captures about 6 hours before expiry, but is in private preview.
  ([place a hold](https://docs.stripe.com/payments/place-a-hold-on-a-payment-method))

[Inferred] For this shop, an operator who confirms shipping after day 7 finds the payment gone. With authorization,
"paid" really means "authorized", capture becomes a step that can fail at shipping time, and the order needs a state for
an expired hold. With an immediate charge, those cases disappear, but every cancellation becomes a refund.

A third option follows from the same docs: save the card and charge it at shipping (`setup_future_usage`). The shopper
is then absent, and Stripe warns that banks are more likely to ask for authentication if the card was only set up for
on-session use. ([Payment Intents](https://docs.stripe.com/payments/payment-intents))

## 5. Refunds

- [Doc] Create one with `payment_intent` and an optional `amount`. Several partial refunds are allowed up to the charged
  total; refunding a fully refunded charge is an error. ([create a refund](https://docs.stripe.com/api/refunds/create))
  In .NET: `RefundService` with
  [`RefundCreateOptions`](https://github.com/stripe/stripe-dotnet/blob/v52.3.0/src/Stripe.net/Services/Refunds/RefundCreateOptions.cs).
- [Doc] Status is `pending`, `requires_action`, `succeeded`, `failed` or `canceled`.
  ([object](https://docs.stripe.com/api/refunds/object)) In live mode a refund can appear successful and fail later.
  ([testing](https://docs.stripe.com/testing#refunds))
- [Doc] Money returns only to the original payment method. If it fails, `refund.failed` is sent, and you must repay the
  customer another way. ([refunds](https://docs.stripe.com/refunds#failed-refunds))
- [Doc] Refunds use the *available* balance, excluding pending funds. If it is too low, a card refund stays `pending`,
  and fails after 45 days. ([refunds](https://docs.stripe.com/refunds))
- [Doc] Canceling a `requires_capture` intent creates no `Refund` object and no refund event.
  ([changelog](https://docs.stripe.com/changelog/basil/2025-03-31/remove-refund-from-partial-capture-and-payment-cancellation-flow))
- [Inferred] After a refund the PaymentIntent stays `succeeded`, so "refunded" must be tracked by the shop or read from
  the refund or charge.

## 6. Idempotency keys

- [Doc] Every v1 `POST` accepts an `Idempotency-Key` of up to 255 characters. The first result is stored, including
  `500` errors, and returned for the same key. The same key with different parameters is an error.
- [Doc] Keys are kept for at least 24 hours. A reused key may then run as a new request.
  ([idempotent requests](https://docs.stripe.com/api/idempotent_requests))
- [Doc] If an application retries across SDK calls or restarts, it should persist a key per operation and send it each
  time. A key derived from a cart id is a documented strategy.
  ([advanced errors](https://docs.stripe.com/error-low-level#sending-idempotency-keys))
- [Doc] `Stripe.net` 52.3.0 adds a random GUID key to each `POST` without one
  ([StripeRequest.cs](https://github.com/stripe/stripe-dotnet/blob/v52.3.0/src/Stripe.net/Infrastructure/Public/StripeRequest.cs)),
  and makes up to 2 network retries by default
  ([SystemNetHttpClient.cs](https://github.com/stripe/stripe-dotnet/blob/v52.3.0/src/Stripe.net/Infrastructure/Public/SystemNetHttpClient.cs)).
  Set your own with `RequestOptions.IdempotencyKey`.

**Existing risk.** [Code] `CreateAsync` is called without `RequestOptions`, and `RabbitMqConsumerHostedService` runs a
failing handler up to 5 times. [Inferred] If the charge succeeds but publishing the result fails, or the message is
redelivered, the next run sends a new key and can charge again.

[Inferred] A key such as `order-{id}-refund` separates operations, but a *new* attempt after a stored decline needs a new
key, or it replays the old answer. Because keys may vanish after 24 hours, a stored PaymentIntent or refund id is the
longer-lasting guard. A retry on the same PaymentIntent (options A and B) avoids creating a second one.

## 7. Declines and 3-D Secure in test mode

[Doc] Use test keys, any future expiry, any three-digit CVC and any postal code. Never use real cards.
([testing](https://docs.stripe.com/testing))

| Scenario | Card number | PaymentMethod for server code |
| --- | --- | --- |
| Success | 4242 4242 4242 4242 | `pm_card_visa` |
| Generic decline | 4000 0000 0000 0002 | `pm_card_visa_chargeDeclined` |
| Insufficient funds | 4000 0000 0000 9995 | `pm_card_visa_chargeDeclinedInsufficientFunds` |
| Expired card | 4000 0000 0000 0069 | `pm_card_chargeDeclinedExpiredCard` |
| Always asks for 3-D Secure | 4000 0027 6000 3184 | `pm_card_authenticationRequired` |
| 3-D Secure, then insufficient funds | 4000 0082 6000 3178 | `pm_card_authenticationRequiredChargeDeclinedInsufficientFunds` |
| Refund `pending`, then `succeeded` | 4000 0000 0000 7726 | `pm_card_pendingRefund` |
| Refund `succeeded`, then `failed` | 4000 0000 0000 5126 | `pm_card_refundFail` |
| Funds go straight to available balance | 4000 0000 0000 0077 | `pm_card_bypassPending` |

- **Decline.** [Doc] `confirmPayment` resolves with an `error` of type `card_error`, with `code` and `decline_code`.
  ([automated testing](https://docs.stripe.com/automated-testing)) Server-side confirmation throws `StripeException`.
  ([.NET errors](https://docs.stripe.com/error-handling?lang=dotnet))
- **3-D Secure.** [Doc] `confirmPayment` shows the challenge or redirects to the bank, and settles only once that is
  finished or timed out. ([status updates](https://docs.stripe.com/payments/payment-intents/verifying-status))
  Test mode shows a mock page where you can approve or fail. A failure returns the intent to
  `requires_payment_method`; an abandoned challenge leaves `requires_action`.
  ([3DS flow](https://docs.stripe.com/payments/3d-secure/authentication-flow))
- **Existing defect.** [Code] `ChargeAsync` returns `Success` whenever `CreateAsync` does not throw, without reading
  `Status`. [Doc] Confirmation can return `requires_action`
  ([confirm](https://docs.stripe.com/api/payment_intents/confirm)). [Inferred] Such an unpaid order would be reported as
  paid. It cannot happen with the two test methods used today, but it could with real card entry.
- **Automated tests.** [Doc] Stripe says the Payment Element has security measures that prevent automated testing, and
  advises mocking its results. ([automated testing](https://docs.stripe.com/automated-testing))
  [Inferred] This matters for the planned Playwright tests: a fake server gateway alone does not replace the card form.

## Not confirmed

- Nothing was run against Stripe: not the flow, the CLI, the Aspire package or the .NET 10 / Angular 22 combination.
- The Stripe account's country, pricing plan, enabled payment methods and default API version. Fees and extended
  authorization depend on them.
- Whether a sandbox can speed up authorization expiry. I found no test card or clock for it.
- Whether a card refund has a maximum age. I found no limit in the pages read.
- Whether test refunds soon after a normal test charge stay `pending`. The refund page says pending balance is excluded;
  the testing page says ordinary test-card refunds succeed immediately.
- The exact limit on confirmations per PaymentIntent.

## Questions for the design tickets

1. Does "paid" mean authorized or captured? How long may an order wait for shipping, and what happens after day 7?
2. Who confirms: the browser (A, B, D) or the server (C)? What does `ProcessPayment` then mean?
3. When is the order created relative to the PaymentIntent, and what happens to abandoned intents, which never expire?
4. Is a decline final for the order, or may the shopper retry? The map lists "payment declined" as an order outcome.
5. Which module stores the PaymentIntent id, refund id and processed event ids? Payments has no database schema today.
6. What if a cancellation races with shipping or capture, or a refund fails later?
7. When is stock checked: before payment, or after it, which makes "insufficient stock" a refund or a canceled hold?
8. Upgrade to `Stripe.net` 53.x first, or stay on 52.x with `@stripe/stripe-js` 9.x?
9. Cards only, or every method enabled in the Dashboard? Some do not support later capture.
10. How do Playwright tests replace the Payment Element, not just the server gateway?
