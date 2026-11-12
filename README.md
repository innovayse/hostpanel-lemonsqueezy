# Hostpanel Lemon Squeezy plugin

[Hostpanel](https://github.com/innovayse/hostpanel) |
[Documentation](https://hostpanel.innovayse.com/docs/) |
[Payment gateway guide](https://hostpanel.innovayse.com/docs/payments/gateways) |
[Discord](https://discord.gg/NfqTkyTgD)

**Configuration.** The settings are listed below. For how payment gateways are set up and how online payments are confirmed, see the [payment gateway guide](https://hostpanel.innovayse.com/docs/payments/gateways) in the Hostpanel documentation.

A payment gateway plugin for [Hostpanel](https://github.com/innovayse/hostpanel), owned and published by Innovayse. Clients pay an invoice on a Lemon Squeezy hosted checkout that is created for exactly the invoice amount. The plugin reads the order from the Lemon Squeezy API to tell whether the invoice is paid, and refunds a paid order on request. It is an external plugin: a separate .NET class library that references only the published `Hostpanel.Sdk` package.

- Plugin id: `lemonsqueezy`, type `Payment`, manifest version 2, capability `endpoints` with one callback route, `POST /webhook`.
- SDK: `Hostpanel.Sdk` **3.5.0** from nuget.org, pinned in `Directory.Packages.props`.
- Target: `net8.0`.
- API: Lemon Squeezy API, `https://api.lemonsqueezy.com/v1`, JSON:API (`application/vnd.api+json`), authenticated with a bearer API key. Test mode and live mode use the same host; the key decides the mode.
- License: proprietary, all rights reserved by Innovayse (see `LICENSE`).

## What it does

| Host operation | Lemon Squeezy API | Notes |
|---|---|---|
| Start a payment | `POST /v1/checkouts` | A checkout on the configured variant with `custom_price` set to the invoice amount in cents, `checkout_data.custom.hostpanel_order` set to the host order number, `product_options.redirect_url` set to the host return address (it must be an absolute `https` address), `product_options.name` set to the invoice text or else the order number (cut to 100 characters, a limit the plugin chose because the reference states none), `product_options.enabled_variants` set to the one variant, `expires_at` 24 hours after the call (`LemonSqueezyPaymentGateway.CheckoutLifetime`), and `test_mode` matching the mode. The checkout id, a UUID, is the gateway order id. Before the payer is sent anywhere, the answer must carry a UUID id, the configured store and variant, the test flag of the mode, the price that was asked for and the order number that was sent, and the page address must be an `https` address on exactly one name below `lemonsqueezy.com` (not the API host, default port, no user information). Anything else is refused. The language of the instruction is not sent. |
| Read the status | `GET /v1/checkouts/{id}`, then the store, then `GET /v1/orders/{id}` | See "How an order is found" and "Payment states". |
| Refund | `GET` checkout, `GET` order, then `POST /v1/orders/{id}/refund` | Full or partial, only for a paid order. See "Refunds". |
| Cancel | not supported | The plugin does not implement `IPaymentCancelPlugin`. |

Amounts: Lemon Squeezy takes and reports whole numbers of cents of the store currency, which is the host's own unit for the 12 two-decimal currencies the plugin lists. An amount that is zero, negative or above 2147483647 (a bound the plugin chose, the reference states none) is refused before any call, and a reported amount outside that range, a fraction, a string or an exponent is never read as paid. The store currency cannot be chosen per checkout, so the `currency` setting must be the currency of the store.

## How an order is found

The API finds no order by checkout. Two things bridge the gap:

1. The host order number travels in the custom data of the checkout. Lemon Squeezy returns the custom data in the checkout when it is read and in the webhook of the order.
2. The webhook records, in the plugin store, which order belongs to the order number. The key is `lsq:order:` followed by the SHA-256 of the order number in lower case hexadecimal (75 characters), and the value is the order id. Nothing else is stored: no index, no list, no timestamp.

A status read fetches the checkout (which carries the order number and the expiry), looks the order id up in the store and, when there is one, fetches the order. A refund does the same.

### The webhook

`POST /webhook` is declared under `api.callbacks`, so the host forwards the raw body and the headers as a `PluginArea.Callback` call. The plugin verifies the sender itself, in this order, and writes nothing before every step has passed:

1. The plugin must have a usable store, mode and signing secret; otherwise 400 and a warning.
2. The body must be at most 256 KiB, checked before it is hashed or parsed.
3. `X-Signature` must be present exactly once and equal the lower case hexadecimal HMAC SHA-256 of the raw body made with the signing secret, compared in constant time. An unsigned request, a signature in upper case, or one with a prefix is refused with 400.
4. The body must be a JSON delivery. The event must be `order_created` or `order_refunded` (an exact match; any other event is acknowledged with 200 and ignored).
5. `data.type` must be `orders`, the id a plain positive number, `store_id` the configured store, and the test flag the one of the configured mode. A signed delivery for another store or mode is refused with 400.
6. `meta.custom_data.hostpanel_order` must be a string that can be an order number. An order made some other way (another integration, the dashboard) is acknowledged with 200 and not recorded, so the other orders of the store never use up the plugin store.

Then, by event and order status:

- `order_created`: recorded, and a new order for the same order number replaces an earlier one (the earlier one may be an order that failed). An order that failed, was judged fraudulent or is refunded is not recorded.
- `order_refunded` with a partial refund: recorded only when nothing is recorded yet, never replacing.
- `order_refunded` with a full refund (`refunded`): the record of that order is removed, and only when it names that order.

The body of a webhook is never trusted for money: it decides which order to look at and nothing else.

The answer is 200 for an accepted delivery, 400 for a refused one and 503 when the store refuses the write. Lemon Squeezy retries a delivery that is not answered 200, up to three more times with exponential backoff (5, 25 and 125 seconds, per its documentation).

### What the store holds, and the limit

- A key is written when an order is recorded, once per payment attempt, and nowhere else. A checkout nobody paid never uses a key.
- A key is removed when the order is refunded in full (by the webhook) or when a status read finds the order failed, fraudulent or refunded.
- The plugin store has no listing and no expiry, and the host caps a plugin at a fixed number of keys (1000 at the time of writing; each value is a short number, far below the size cap). So the key of a paid order that is not refunded in full stays: a refund needs it, and nothing can find it later to remove it. **The honest throughput limit is therefore about one thousand paid orders that are not refunded in full, over the life of the installation.** When the cap is reached the write fails, the webhook answers 503 and logs a warning, and Lemon Squeezy retries for a few minutes. An order that cannot be recorded in that time is not found by a status read: its checkout stays pending, then is declined one hour after it expired, although the payer paid. The order is then reconciled by hand in Lemon Squeezy. The limit goes away when the plugin store gets a listing or an expiry; until then, watch for the 503 warning.
- The store is deliberately not emptied at the expiry of a checkout: an entry exists only for an order Lemon Squeezy reported, and a refund of that order may come long after the checkout expired.
- A delivery of `order_created` that is retried after the order was refunded in full can record an order that is already final. A later status read removes it; if nobody reads it, it keeps one key.

## Payment states

The state is read from the API every time, and only the order says whether money moved.

| Situation | Host state | Raw status | Why |
|---|---|---|---|
| Order `paid`, total equals the checkout price, currency and test flag match | `Paid` | `Paid` | The answer carries the order id as transaction id, the total and the numeric currency, which the host compares with the invoice. |
| No order recorded, checkout open or expired less than an hour ago | `Pending` | `AwaitingOrder` | The webhook may still arrive. The hour is the plugin's own grace for a late webhook (`LemonSqueezyStatusReader.ExpiryGrace`). |
| No order recorded, checkout expired more than an hour ago | `Declined` | `Expired` | |
| Order `pending` or an unknown word | `Pending` | `Pending` or `Unknown` | Never read as success. |
| Order `partial_refund` | `Pending` | `PartialRefund` | Only an order that is `paid` counts as paid. A warning is logged. |
| Order `failed`, `fraudulent` or `refunded` | `Declined` | `Failed`, `Fraudulent` or `Refunded` | The record is removed. A warning is logged, because the host may have credited it earlier. |
| Lemon Squeezy does not know the checkout | `Declined` | `NotFound` | See below. |
| An answer that does not check out | `Pending` | `Unknown` | A warning is logged and nothing is credited. |

Lemon Squeezy words are read by exact match with the lower case, underscore separated spelling it documents; a word with another case, a sign, spaces or a list is unknown. The raw status is always the name of the parsed enum member, never text copied from an answer. The currency is matched exactly (`USD`, not `usd`).

An order that says `paid` is still pending, with a warning, unless the order is the one asked for, of the configured store, in the configured currency, with the test flag of the mode, and its total is a positive whole number equal to the `custom_price` the checkout reports. The total includes tax, so a store that adds tax on top of the price will never match: price the product tax inclusive, or the store must collect no tax on these checkouts.

A checkout under the key of the mode that Lemon Squeezy does not know is declined, unless the other mode is set up and its key knows the checkout: then the plugin raises a clear mode mismatch, because the payment was made in the other mode. Every other failure (401, 403, 422, 429, 5xx, a timeout, a broken connection) is raised and never read as a state, so the host asks again.

## Refunds

- The checkout, the recorded order and the order are read first. Money is moved only for a `paid`, `partial_refund` or `refunded` order of the configured store, in the configured currency, with the test flag of the mode and readable amounts.
- Lemon Squeezy takes no idempotency key. The order reports `refunded_amount`, the total refunded so far. When that already reaches the host's `AlreadyRefundedMinor` plus this amount, the refund is a repeat of one that happened, and nothing is sent. So the same refund asked twice, or retried after a timeout or a crash, is sent at most once.
- Otherwise the amount is checked (the order total must cover the amount already refunded plus this refund, and the amount must not exceed what is left) and `POST /v1/orders/{id}/refund` is sent once with `data.attributes.amount`. The answer must be the same order with a `refunded_amount` that reflects the refund, or the refund is raised as not confirmed.
- The API answers a refund with the order, not with a refund, so there is no refund id. The reference is `lsq-refund-{orderId}-{total}`, where the total is `AlreadyRefundedMinor` plus the amount: what the order has refunded once this refund is done. The host repeats `AlreadyRefundedMinor` on every retry, so a retry gets the same reference. The host's refund id is logged, and is not sent, because the API takes none.
- A refund made in the Lemon Squeezy dashboard raises `refunded_amount` too. A host refund that the total already covers then looks like a repeat and is not sent, which is safer than paying twice; the administrator reconciles it by hand.
- A refund request that times out or loses its connection is raised, never reported as done, although Lemon Squeezy may have made the refund. The host's retry finds it through `refunded_amount`.
- The overload of `RefundAsync` without the refunded total throws `NotSupportedException`: the host calls the one with the instruction.

## Calls to Lemon Squeezy

- **Timeout.** One call may take 30 seconds, measured on an injected `TimeProvider` (the public constructor of the gateway uses the system clock, an internal constructor takes the clock, and the tests drive a fake one without waiting). After that it is raised as a timeout, which is never read as a state.
- **Size.** An answer is read only up to 1 MiB (1,048,576 bytes), for a success and for a failure alike. The headers are read first. An answer that announces more is refused without reading its body, and one that does not announce its length is read in steps and abandoned as soon as it passes the limit. Either way the call is raised as too large.
- **Redirects.** The HTTP client of the host follows redirects on its own and this plugin cannot switch that off, so a redirect cannot be stopped before the request is repeated at the new address. What the plugin guarantees is that the final answer must come from `api.lemonsqueezy.com` over `https`; an answer from any other host, or one that does not say where it came from, is never read and is raised as redirected away.
- **What a failure shows.** A failure carries the operation, its kind (`Refused`, `NotFound`, `RateLimited`, `ServerError`, `Timeout`, `Transport`, `Unreadable`, `TooLarge`, `RedirectedAway`, each with a fixed number), the HTTP status, and the error title and source pointer only when they are exactly on an allow list. It carries no inner exception, no response body and no key. A timeout and a connection failure are logged with the exception type only.
- **Secrets.** The API key is sent only in the `Authorization` header. The webhook signing secret is only used to compute a signature. Neither is ever logged, and a refusal names a setting, never its value.
- **Cost.** A read of an open checkout is one call, a read of a recorded order is two, and a refund is three. Lemon Squeezy's rate limit is not stated in the reference pages this plugin was written from (see the assumptions), so a 429 is raised as `RateLimited` and the host asks again.

## Settings

Configured on the Integrations page after installing the plugin.

| Key | Type | Required | Meaning |
|---|---|---|---|
| `mode` | select: `test`, `live` | yes | Which mode is used: its key, store and variant. An empty value means test; any other value is refused, so a typo cannot reach live money. |
| `test_api_key` | secret | for test mode | An API key created in Lemon Squeezy while test mode is on. Stored encrypted by the host and never logged. |
| `test_store_id` | text | for test mode | The id of the store in test mode, a positive whole number. |
| `test_variant_id` | text | for test mode | The id of the variant checkouts are created on in test mode. Each checkout charges the invoice amount, not the variant price. |
| `live_api_key` | secret | for live mode | An API key created while test mode is off. |
| `live_store_id` | text | for live mode | The id of the store. |
| `live_variant_id` | text | for live mode | The id of the variant. |
| `webhook_secret` | secret | for the webhook | The signing secret of the Lemon Squeezy webhook that sends `order_created` and `order_refunded` to the callback address of this plugin. Without it every delivery is refused and no order can be recorded. |
| `currency` | select, default `USD` | yes | The currency of the store: `AUD`, `CAD`, `CHF`, `DKK`, `EUR`, `GBP`, `NOK`, `NZD`, `PLN`, `SEK`, `SGD` or `USD`. The host offers Lemon Squeezy only for invoices in this currency. |

The keys, stores and variants of the mode that is not in use may stay empty. When the other mode's key is saved, the plugin uses it for one extra look to tell a payment made in the other mode from one that does not exist. The same key saved for both modes is refused before any call. Settings are trimmed before they are used.

The mode labels and every setting text are available in English, Russian and Armenian.

### Setting up the webhook in Lemon Squeezy

Create a webhook in the store (Settings, Webhooks, or the API) with the callback address of the plugin, `https://<your host>/api/plugins/lemonsqueezy/callback/webhook`, a signing secret between 6 and 40 characters (the one saved in `webhook_secret`), and the events `order_created` and `order_refunded`. Test mode and live mode keep their own webhooks, so a webhook is made in each mode that is used.

## Assumptions to verify in the sandbox

These follow the Lemon Squeezy API reference and webhook pages and have not been run against Lemon Squeezy from this repository, because the tests never reach the network:

- `test_mode` is accepted in the attributes of the create checkout request and echoed on the checkout, as the attribute list of the reference says. Test mode and live mode have their own API keys, stores and variants (so the ids differ).
- `custom_price` is a positive integer in cents of the store currency; the checkout cannot be given another currency. The minimum and the maximum, and what `expires_at` may be (a bound on how far ahead), are not documented.
- Reading a checkout returns `checkout_data.custom` as the object that was sent (the reference shows an empty array when there is none), and still answers for a checkout that has expired. If it answers 404 for an expired checkout, an unpaid expired checkout is declined at once instead of an hour later, and a paid one is found through its recorded order only if the webhook was recorded before the checkout was deleted.
- The webhook carries the custom data as `meta.custom_data` with string values kept as strings (a number would not be read as an order number). The reference sample shows `event_name` and `custom_data` in `meta` and no test flag there; the plugin reads the flag from `meta.test_mode`, else from the order's `test_mode`, else from the first order item, and refuses a delivery when none says it.
- The host forwards the `X-Signature` header to a callback. The signature is the lower case hexadecimal HMAC SHA-256 of the raw body, as the signing page's example shows.
- An order's `total` includes tax, and `refunded_amount` is present on a read order and updated in the answer of a refund. The refund answer carries no refund id.
- A refund can be made for the amount asked as long as it does not exceed what is left; whether Lemon Squeezy limits refunds by age or by payment method is not stated, and a refusal is raised with its status.
- A failure answer is a JSON:API `errors` list whose `title` is the reason phrase of the HTTP status and whose `source.pointer` names the member of the request. Only `Unauthorized` is shown in the reference, so the allow list of titles is the standard reason phrases and the allow list of pointers is the members this plugin sends.
- A checkout page is `https://<store>.lemonsqueezy.com/checkout/custom/{id}`, as the reference sample shows. A store with a custom domain would be refused, which fails closed.
- `product_options.name` of up to 100 characters, a `redirect_url` that is an `https` address, and `enabled_variants` with one variant are accepted.
- The rate limit of the API is not stated on the pages read. The plugin does not pace its calls and raises a 429.
- The plugin store accepts 1000 keys per plugin and refuses a write beyond that, as the host documents; the exception it raises is not known, so any failure of a write is answered 503.
- The 12 currencies listed are ones a store can have, all with two decimals.

## Marketplace listing

The cover and three screenshots are in `screenshots/` and ship in the package, each 1600 by 1000 pixels; their editable SVG sources are in `design/`. Only generic example data is shown.

## Brand assets

The plugin icon, the cover and the screenshots show the official Lemon Squeezy mark, unaltered: the four yellow paths of the lemon, as the official brand page serves it. The source is the brand page https://www.lemonsqueezy.com/brand, which shows the mark as `https://cdn.prod.website-files.com/6347244ba8d63489ba51c08e/6347244ba8d63469e851c0d6_footer%20small%20logo.svg`. The page's own brand kit download sits behind a checkout, so the mark was taken from the page itself; it was not compared with the kit. The icon adds only `role="img"` and a `title`; the cover and the screenshots only place and scale the same paths. The Lemon Squeezy name and logo belong to Lemon Squeezy, LLC and are used here only to identify the service this plugin connects to; they are not licensed under this repository's license.

## Development

Rules for changing this repository are in [rules/](rules/README.md). Build and test in a container with the repository's `.editorconfig`; warnings are errors:

```bash
dotnet build -p:NuGetAudit=false
dotnet test --no-build
```

Releases are made only by a maintainer, as described in [rules/plugin.md](rules/plugin.md).
