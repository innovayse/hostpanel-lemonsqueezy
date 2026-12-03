# Hostpanel Lemon Squeezy plugin

[Hostpanel](https://github.com/innovayse/hostpanel) |
[Documentation](https://hostpanel.innovayse.com/docs/) |
[Payment gateway guide](https://hostpanel.innovayse.com/docs/payments/gateways) |
[Discord](https://discord.gg/NfqTkyTgD)

**Configuration.** The settings are listed below. For how payment gateways are set up and how online payments are
confirmed, see the [payment gateway guide](https://hostpanel.innovayse.com/docs/payments/gateways) in the Hostpanel
documentation.

A payment gateway plugin for [Hostpanel](https://github.com/innovayse/hostpanel), owned and published by Innovayse.
Clients pay an invoice on a Lemon Squeezy hosted checkout that is created for exactly the invoice amount. The plugin
reads the order from the Lemon Squeezy API to tell whether the invoice is paid, and refunds a paid order on request. It
is an external plugin: a separate .NET class library that references only the published `Hostpanel.Sdk` package.

- Plugin id: `lemonsqueezy`, type `Payment`, manifest version 2, capability `endpoints` with one callback route, `POST
  /webhook`.
- SDK: `Hostpanel.Sdk` **3.19.0** from nuget.org, pinned in `Directory.Packages.props`.
- Target: `net8.0`.
- API: Lemon Squeezy API, `https://api.lemonsqueezy.com/v1`, JSON:API (`application/vnd.api+json`), authenticated with a
  bearer API key. Test mode and live mode use the same host; the key decides the mode.
- License: proprietary, all rights reserved by Innovayse (see `LICENSE`).

## What it does

| Host operation | Lemon Squeezy API | Notes |
|---|---|---|
| Start a payment | `POST /v1/checkouts` | A checkout on the configured variant with `custom_price` set to the invoice amount in cents, `checkout_data.custom.hostpanel_order` set to the host order number, `product_options.redirect_url` set to the host return address (it must be an absolute `https` address), `product_options.name` set to the invoice text or else the order number (cut to 100 characters, a limit the plugin chose because the reference states none), `product_options.enabled_variants` set to the one variant, `checkout_options.discount` set to `false` (the reference says `false` hides the discount code field; a discount would change the total, so the order would not match the price of the checkout and stay pending), `expires_at` 24 hours after the call (`LemonSqueezyPaymentGateway.CheckoutLifetime`), and `test_mode` matching the mode. The checkout id, a UUID, is the gateway order id. Before the payer is sent anywhere, the answer must carry a UUID id, the configured store and variant, the test flag of the mode, the price that was asked for and the order number that was sent, and the page address must be an `https` address on exactly one name below `lemonsqueezy.com` (not the API host, default port, no user information). Anything else is refused. When the host knows the payer's e-mail address it is sent as `checkout_data.email`, so the payer does not retype it (an address that cannot be one is left out; it is sent only to Lemon Squeezy and never logged), the payer's name as `checkout_data.name` (a name that cannot be one is left out, and it is handled the same way), and a language of the instruction that Lemon Squeezy documents for the page (`checkout_options.locale`: bg, hr, cs, da, nl, en, et, fil, fi, fr, de, el, hu, id, it, ja, ko, lv, lt, ms, mt, pl, pt, ro, ru, zh-CN, sk, sl, es, sv, th, tr, vi) is sent as `locale`; any other language is not sent and the page opens in the store language. |
| Read the status | `GET /v1/checkouts/{id}`, then the store, then `GET /v1/orders/{id}` | See "How an order is found" and "Payment states". |
| Test Connection | `GET /v1/stores/{id}`, then `GET /v1/variants/{id}` | Two authenticated reads (`IPluginStatus`). A missing or unusable setting (the webhook signing secret included), a refused key, an outage, a store or variant that does not exist for the key of the mode, and a store whose currency is not the `currency` setting are reported as unavailable, with no key and no Lemon Squeezy text. When the plugin store holds 80 percent or more of the 1000 keys the host allows (800), the report is degraded and says so. The count covers payment attempts, paid orders and refund journals. |
| Refund | `GET` checkout, `GET` order, then `POST /v1/orders/{id}/refund` | Full or partial, only for a paid order. See "Refunds". |
| Cancel | not supported | The plugin does not implement `IPaymentCancelPlugin`. |

Retries: Lemon Squeezy takes no idempotency key, so a repeated start of the same payment (the same host order number) first reads back the checkout remembered for it. That checkout is handed out again, and no second one is created, when it is still the checkout that would be created now (same store, variant, mode, price and order number, on a store page), has more than one hour left (`LemonSqueezyPaymentGateway.ReuseMargin`) and no order is recorded for it. Otherwise (checkout unknown, nearly expired, other amount, already ordered, or the remembered hint expired) a new checkout is created. The payer's e-mail address, name and language of the first attempt stay on the reused checkout.

Currency: the plugin answers `AcceptsCurrency` true only for the numeric code of the configured `currency` setting, so the host offers the gateway only for invoices in that currency.

Amounts: Lemon Squeezy takes and reports whole numbers of cents of the store currency, which is the host's own unit for
the 12 two-decimal currencies the plugin lists. An amount that is zero, negative or above 2147483647 (a bound the plugin
chose, the reference states none) is refused before any call, and a reported amount outside that range, a fraction, a
string or an exponent is never read as paid. The store currency cannot be chosen per checkout, so the `currency` setting
must be the currency of the store.

## How an order is found

The API finds no order by checkout. Two things bridge the gap:

1. The host order number travels in the custom data of the checkout. Lemon Squeezy returns the custom data in the
   checkout when it is read and in the webhook of the order.
2. The webhook records, in the plugin store, which order belongs to the order number. The key is `lsq:order:` followed
   by the SHA-256 of the order number in lower case hexadecimal (74 characters), and the value is the order id. Nothing
   else is stored: no index, no list, no timestamp.

A status read fetches the checkout (which carries the order number and the expiry), looks the order id up in the store
and, when there is one, fetches the order. A refund does the same.

### The webhook

`POST /webhook` is declared under `api.callbacks`, so the host forwards the raw body and the headers as a
`PluginArea.Callback` call. The plugin verifies the sender itself, in this order, and writes nothing before every step
has passed:

1. The plugin must have a usable store, mode and signing secret; otherwise 400 and a warning.
2. The body must be at most 256 KiB, checked before it is hashed or parsed.
3. `X-Signature` must be present exactly once and equal the lower case hexadecimal HMAC SHA-256 of the raw body made
   with the signing secret, compared in constant time. An unsigned request, a signature in upper case, or one with a
   prefix is refused with 400.
4. The body must be a JSON delivery. The event must be `order_created` or `order_refunded` (an exact match; any other
   event is acknowledged with 200 and ignored).
5. `data.type` must be `orders`, the id a plain positive number, `store_id` the configured store, and the test flag the
   one of the configured mode. A signed delivery for another store or mode is refused with 400.
6. `meta.custom_data.hostpanel_order` must be a string that can be an order number. An order made some other way
   (another integration, the dashboard) is acknowledged with 200 and not recorded, so the other orders of the store
   never use up the plugin store.

Then, by event and order status:

- `order_created`: recorded, and a later order for the same order number replaces an earlier one (the earlier one may be
  an order that failed). The write is conditional: an order is replaced only by an order with a larger id, which is how
  the plugin reads "later" (the ids of orders grow with time), so a delivery of `order_created` that is replayed late
  never puts an older order back. An order that failed or was judged fraudulent is not recorded.
- `order_refunded`, partial or full: recorded only when nothing is recorded yet, never replacing. An order refunded in
  full is kept like every other record (see "What the store holds, and the limit").

The body of a webhook is never trusted for money: it decides which order to look at and nothing else.

The answer is 200 for an accepted delivery, 400 for a refused one and 503 when a call to the plugin store fails. Only a
full store is answered 503: the quota failure of the store (`PluginStoreQuotaException`) is caught as it is, and any
other fault, in the plugin's own code or in the host's store, is not caught, so it is never mistaken for a full store.
Lemon Squeezy retries a delivery that is not
answered 200, up to three more times with exponential backoff (5, 25 and 125 seconds, per its documentation).

### What the store holds, and the limit

- Three kinds of key are written, and every one of them expires. When a payment is created, the checkout it was made
  with is remembered under the order number for two days (the checkout lives 24 hours, the status reader waits an hour
  after that for a late order, and the rest is margin). When the webhook reports an order, the order id is recorded
  under the order number for 30 days, the longest time the host keeps a value (`PluginStoreLimits.MaxTimeToLive`). When
  a refund is started, its journal is written under the order id for 30 days. A checkout nobody pays leaves only its
  two day hint.
- An order record is removed early only when no refund can follow: when a status read finds the order failed or
  fraudulent. A refund does not need the record: the host passes the order id it stored from this plugin's paid status,
  and the plugin refunds that order. The record serves the status read, and the refund of a payment the host holds no
  order id for.
- The host caps a plugin at 1000 keys (`PluginStoreLimits.MaxKeys`; an expired key does not count). **The throughput
  limit is therefore the payment attempts of the last two days plus the paid orders and the refunds of the last 30
  days, together at most 1000, and not the orders of all time.** A payment that is created while the store is full is
  still handed to the payer, without its hint, and a warning is logged; the host's polling then settles it. When the
  cap is reached the webhook cannot record an order: it answers 503 and logs a warning, and Lemon Squeezy retries for a
  few minutes. An order that cannot be recorded in that time is not found by a status read: its checkout stays pending,
  then is declined one hour after it expired, although the payer paid. The order is then reconciled by hand in Lemon
  Squeezy. Watch for the 503 warning. Test Connection counts every kind of key (thirty-two listings for the records and
  the hints, one for each first hexadecimal digit, and nine for the journals, because the host lists at most 200 keys of
  a prefix) and reports the plugin as degraded from 800 keys, 80 percent of the cap, so the limit is seen before the
  first order fails.
- A payment the host holds no order id for (one made before the host kept it) can be refunded through its record only
  for 30 days after the webhook. After that the refund is refused as `OrderNotRecorded` and is made in the Lemon Squeezy
  dashboard.
- The first record of an order is written only if the key is free (`IPluginStoreAdvanced.SetIfAbsentAsync`), so two
  webhooks for one order cannot both record it. The plugin needs the advanced store, which ships in host 0.8.0 (`IPluginStoreAdvanced`, implemented by the host's plugin store), and
  refuses to start on a host that has only the plain `IPluginStore`, instead of writing keys that never expire.

### The webhook asks the host to read the payment

When the host offers `IPluginHostPaymentApi`, the webhook of a newly recorded `order_created` finds the checkout that
the payment was created with (the two day hint) and calls `RequestOrderReadAsync` with it, once. The delivery settles
nothing: the host calls this plugin's status read, which reads the order from the API as always. A replay of the same
delivery, a refund notice, a failed order and a refused delivery ask nothing. When the hint has expired the order is
recorded and acknowledged, and the host's polling settles the payment. A host that does not offer the interface, or that
ignores the request, behaves exactly as before.

## Lemon Squeezy is the merchant of record, and tax

Lemon Squeezy sells to the payer as the merchant of record: it is the seller on the receipt, and it calculates, collects
and remits sales tax and VAT itself (see <https://docs.lemonsqueezy.com/help/payments/merchant-of-record>). Hostpanel
and the plugin never calculate, add or report tax for a Lemon Squeezy payment, and the plugin sends no tax field to the
checkout.

- **What the invoice amount means.** The host's invoice amount is the price of the checkout (`custom_price`, in cents of
  the store currency). A payment is paid when the order's priced amount equals that price, as described under "Payment
  states".
- **Tax included in the price** (`tax_inclusive` true on the order): the payer pays exactly the invoice amount, and the
  tax is part of it. The order total equals the invoice amount.
- **Tax added on top** (`tax_inclusive` false): the invoice amount is the pre-tax subtotal, and Lemon Squeezy adds the
  tax for the payer's country, so the payer is charged more than the invoice amount. The order is still paid for the
  invoice amount: the plugin compares the subtotal, not the total, and the invoice is credited by its own amount.
- Which of the two applies is a setting of the Lemon Squeezy store and of the payer's country, not of this plugin.
  The amount the payer actually pays, and the tax in it, are on Lemon Squeezy's receipt and in its dashboard, not in
  Hostpanel; the net you receive after Lemon Squeezy's fees and tax is paid out by Lemon Squeezy.
- A refund is limited by what the order can give back (its total, tax included), and Lemon Squeezy decides how the tax
  part is returned.
- The billing country and the payer's tax number are not sent from Hostpanel; the payer enters them on the Lemon
  Squeezy page.

## Payment states

The state is read from the API every time, and only the order says whether money moved.

| Situation | Host state | Raw status | Why |
|---|---|---|---|
| Order `paid`, total equals the checkout price, currency and test flag match | `Paid` | `Paid` | The answer carries the order id as transaction id, the total and the numeric currency, which the host compares with the invoice. |
| No order recorded, checkout open or expired less than an hour ago | `Pending` | `AwaitingOrder` | The webhook may still arrive. The hour is the plugin's own grace for a late webhook (`LemonSqueezyStatusReader.ExpiryGrace`). |
| No order recorded, checkout expired more than an hour ago | `Declined` | `Expired` | |
| Order `pending` or an unknown word | `Pending` | `Pending` or `Unknown` | Never read as success. |
| Order `partial_refund` | `Pending` | `PartialRefund` | Only an order that is `paid` counts as paid. A warning is logged. |
| Order `failed` or `refunded` | `Declined` | `Failed` or `Refunded` | A warning is logged, because the host may have credited it earlier. The record is removed for `failed` only; a `refunded` order keeps it for the retry of the last refund. |
| Order `fraudulent` | `Reversed` | `Fraudulent` | Lemon Squeezy itself took the payment back, with no refund from the host. A host that knows the state (0.12.0) reverses the payment it recorded and reopens the invoice; a warning is logged and the record is removed, because no refund can follow. |
| Lemon Squeezy does not know the checkout | `Declined` | `NotFound` | See below. |
| An answer that does not check out | `Pending` | `Unknown` | A warning is logged and nothing is credited. |

Lemon Squeezy words are read by exact match with the lower case, underscore separated spelling it documents; a word with
another case, a sign, spaces or a list is unknown. The raw status is always the name of the parsed enum member, never
text copied from an answer. The currency is matched exactly (`USD`, not `usd`).

An order that says `paid` is still pending, with a warning, unless the order is the one asked for, of the configured
store, in the configured currency, with the test flag of the mode, and its total is a positive whole number equal to the
`custom_price` the checkout reports. The amount that is compared is the one the order says it was priced with
(`tax_inclusive`): the total when the tax is inside the price, and the subtotal when the store adds tax on top, so a tax
that Lemon Squeezy adds on top is not counted as part of the invoice and the order is still paid for the invoice amount.
An order that does not say how it was priced stays pending, and so does one whose amount does not match. The refund
limit still uses the total, because that is what the order can give back.

A checkout that Lemon Squeezy does not know under the key of the configured mode is declined, as the SDK defines for a
session the gateway does not know. The other mode's key is never tried, so a test key never touches live and the
reverse; a payment made in the other mode is therefore indistinguishable from a checkout that does not exist, and the
administrator finds it by the mode in use.

`Declined` after the expiry cannot tell a checkout nobody paid from one whose payment was made but whose webhook
delivery was lost or failed (see the limit above): in both cases no order is recorded. A paid order whose delivery was
lost is reconciled by hand in Lemon Squeezy.

A `Refunded` status is reported as `Declined`, never as a payment: the host must not credit such an order again, and a
credit it made earlier is for the administrator to review.

Every other failure (401, 403, 422, 429, 5xx, a timeout, a broken connection) is raised and never read as a state, so
the host asks again.

### Currency, billing country and the host's own currency

Since 1.4.0 the checkout is prefilled with the payer's billing country (`checkout_data.billing_address.country`, an
ISO 3166-1 alpha-2 code in upper case; Lemon Squeezy marks no `checkout_data` field as required, so the country alone
is accepted). Anything that is not two ASCII letters is left out and the payer picks the country on the page. The tax
number and the postal code are never sent. When the host states the currency of an invoice or of a refund
(`PaymentInstruction.Currency`, `RefundInstruction.Currency`) and it is not the currency of the store, the plugin refuses
it before any call (`UnsupportedCurrency`), so a payment or a refund is never made in the wrong currency; a host that
states none is charged in the configured currency, as before.

## Refunds

- When the host passes the order id this plugin reported as paid (`RefundInstruction.TransactionId`), that order is read
  and refunded directly, with no webhook record (the checkout is read only to find a journal an earlier release may have left, and a refund is refused as unclear when that journal cannot be ruled out). Lemon Squeezy documents no custom data on an
  order, so the order cannot be tied back to the checkout here: a refund by order id trusts the order id the host stored, which this plugin reported as the paid status's transaction id, and nothing else ties it to the checkout. Otherwise the
  checkout and the recorded order are read first. In both cases money is moved only for a `paid`, `partial_refund` or
  `refunded` order of the configured store, in the configured currency, with the test flag of the mode and readable
  amounts.
- Lemon Squeezy takes no idempotency key. The order reports `refunded_amount`, the total refunded so far. When that
  already reaches the host's `AlreadyRefundedMinor` plus this amount, the refund is a repeat of one that happened, and
  nothing is sent. So the same refund asked twice, or retried after a timeout or a crash, is sent at most once.
- Otherwise the amount is checked (the order total must cover the amount already refunded plus this refund, and the
  amount must not exceed what is left) and `POST /v1/orders/{id}/refund` is sent once with `data.attributes.amount`. The
  answer must be the same order with a `refunded_amount` that reflects the refund, or the refund is raised as not
  confirmed.
- The API answers a refund with the order, not with a refund, so there is no refund id. The reference is
  `lsq-refund-{orderId}-{total}`, where the total is `AlreadyRefundedMinor` plus the amount: what the order has refunded
  once this refund is done. The host repeats `AlreadyRefundedMinor` on every retry, so a retry gets the same reference.
  The host's refund id is logged, and is not sent, because the API takes none.
- A refund made in the Lemon Squeezy dashboard raises `refunded_amount` too. A host refund that the total already covers
  then looks like a repeat and is not sent, which is safer than paying twice; the administrator reconciles it by hand.
  When the total covers a refund but the order's record holds no journal of that refund id, a warning is logged, and the
  reference that is answered is **not proof that this plugin refunded anything**: it only says the order shows the
  amount.
- The host's refund id (as a SHA-256 digest) and the amount are written to the order's journal
  (`lsq:refund:{orderId}`, kept 30 days) in the plugin store before
  the request is sent (a journal). A refund request that times out or loses its connection is raised, never reported as
  done, although Lemon Squeezy may have made the refund. The retry reads the order: when `refunded_amount` shows the
  refund it answers the reference; when the order still shows the old total, the journal says the request was started,
  so **nothing is sent again** and the retry is refused as `RefundOutcomeUnclear`. A refusal by Lemon Squeezy (the
  documented client errors 400, 405 and 422, a missing order, a key that may not refund) proves the request had no
  effect, so the journal is cleared and the next retry sends it. Every other 4xx (for example 408, 409 or 410) is an
  unexpected status, not a refusal. A rate limit, a request timeout, a status that is not followed (1xx, 3xx), an
  unexpected status, a server fault, an unreadable answer and an answer that does not confirm the refund prove nothing,
  so the journal stays. While the order does not yet show the refund of a journal, a refund with another refund id is
  refused as `RefundOutcomeUnclear`; and the webhook never replaces the record of an order that has a journal. Because
  the record of an order that has a journal is never replaced, a second order paid on the same checkout after a refund is not
  recorded: the record keeps the first order, so the plugin does not see the second one, and an administrator reconciles
  it by hand in Lemon Squeezy. If the journal cannot be written the store's failure is raised and nothing is sent. The
  same refund id used for another amount is refused as `RefundChanged`.
- The overload of `RefundAsync` without the refunded total throws `NotSupportedException`: the host calls the one with
  the instruction.

### A refund that is stuck

A refund is stuck when every retry is refused as `RefundOutcomeUnclear` (the log line says that order `<id>` does not
show refund `<refund id>`, which was started earlier). The same refusal stops a new refund of the same order, with
another refund id, while the order does not show the stuck one: the log line then says that the order holds the journal
of another refund that may have been made. The plugin cannot tell by itself whether Lemon Squeezy made the refund,
because the order may take a while to show it. The total a journal waits for (`ExpectedTotalMinor`) is the host's
refunded count plus the amount of the refund, taken from the host and not from Lemon Squeezy. A refund made in the Lemon
Squeezy dashboard raises the order's `refunded_amount` without the host knowing, so the host's count can fall behind and
a journal can look shown too early, or a new refund can look like a repeat. An administrator decides:

1. Open the order in the Lemon Squeezy dashboard and look at its refunds.
2. If the refund is there, it was made, and the order shows it in `refunded_amount` soon, which ends the stuck state by
   itself on the next retry. If the dashboard shows it and the retries are still refused, record it in the host instead:
   refund the invoice as a Manual refund, with Lemon Squeezy as the gateway and the dashboard's refund as the
   transaction id. The plugin is not asked for that refund again.
3. If the refund is not there, make it in the Lemon Squeezy dashboard and record it in the host as a Manual refund in
   the same way. The plugin has no setting that releases a journal: it never releases one by itself, because a refund
   that was made but not shown and one that was never sent look the same.

## Calls to Lemon Squeezy

- **Timeout.** Sending a call may take 30 seconds and reading its answer may take another 30, measured by the SDK's
  `PluginHttp` on an injected `TimeProvider` (the public constructor of the gateway uses the system clock, an internal
  constructor takes the clock, and the tests drive a fake one without waiting). After that it is raised as a timeout,
  which is never read as a state. A refused or dropped connection arrives from `PluginHttp` as a transport fault and is
  raised as a transport failure.
- **Size.** An answer is read only up to 1 MiB (1,048,576 bytes), for a success and for a failure alike. The headers are
  read first. `PluginHttp` refuses an answer that announces more without reading its body, and abandons one that does
  not announce its length as soon as it passes the limit. Either way the call is raised as too large.
- **Redirects.** A host of 3.7.0 or later does not follow redirects, so a 3xx answer reaches the plugin as it is and is
  raised as an unexpected status; the plugin sends no second request. For a host that still follows them, the final
  answer must come from `api.lemonsqueezy.com` over `https` (`PluginHttp.EnsureFinalHost`); an answer from any other
  host, or one that does not say where it came from, is never read and is raised as redirected away.
- **What a failure shows.** A failure carries the operation, its kind (`Refused` for 400, 405 and 422 only, `NotFound`,
  `Unauthorized` for 401 and 403, `RateLimited`, `ServerError`, `Timeout`, `Transport`, `Unreadable`, `TooLarge`,
  `RedirectedAway`, `UnexpectedStatus`, each with a fixed number), the HTTP status, and the error title and source
  pointer only when they are exactly on an allow list. It carries no inner exception, no response body and no key. A
  timeout and a connection failure are logged with a fixed message and no exception.
- **Secrets.** The API key is sent only in the `Authorization` header. The webhook signing secret is only used to
  compute a signature. Neither is ever logged, and a refusal names a setting, never its value.
- **Cost.** A read of an open checkout is one call, a read of a recorded order is two, and a refund is three. Lemon
  Squeezy's rate limit is not stated in the reference pages this plugin was written from (see the assumptions), so a 429
  is raised as `RateLimited` and the host asks again.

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
| `webhook_secret` | secret | yes | The signing secret of the Lemon Squeezy webhook that sends `order_created` and `order_refunded` to the callback address of this plugin. Without it every delivery is refused and no order can be recorded, so a payment is not started either: creating one is refused as `SettingMissing` naming this setting. |
| `currency` | select, default `USD` | yes | The currency of the store: `AUD`, `CAD`, `CHF`, `DKK`, `EUR`, `GBP`, `NOK`, `NZD`, `PLN`, `SEK`, `SGD` or `USD`. The host offers Lemon Squeezy only for invoices in this currency. |

The keys, stores and variants of the mode that is not in use may stay empty. The same key saved for both modes is
refused before any call. Settings are trimmed before they are used.

The mode labels and every setting text are available in English, Russian and Armenian.

### Setting up the webhook in Lemon Squeezy

Create a webhook in the store (Settings, Webhooks, or the API) with the callback address of the plugin, `https://<your
host>/api/plugins/lemonsqueezy/callback/webhook`, a signing secret between 6 and 40 characters (the one saved in
`webhook_secret`), and the events `order_created` and `order_refunded`. Test mode and live mode keep their own webhooks,
so a webhook is made in each mode that is used.

## Assumptions to verify in the sandbox

These follow the Lemon Squeezy API reference and webhook pages and have not been run against Lemon Squeezy from this
repository, because the tests never reach the network:

- `test_mode` is accepted in the attributes of the create checkout request and echoed on the checkout, as the attribute
  list of the reference says. Test mode and live mode have their own API keys, stores and variants (so the ids differ).
- `custom_price` is a positive integer in cents of the store currency; the checkout cannot be given another currency.
  The minimum and the maximum, and what `expires_at` may be (a bound on how far ahead), are not documented.
- Reading a checkout returns `checkout_data.custom` as the object that was sent (the reference shows an empty array when
  there is none), and still answers for a checkout that has expired. If it answers 404 for an expired checkout, an
  unpaid expired checkout is declined at once instead of an hour later, and a paid one is found through its recorded
  order only if the webhook was recorded before the checkout was deleted.
- The webhook carries the custom data as `meta.custom_data` with string values kept as strings (a number would not be
  read as an order number). The reference sample shows `event_name` and `custom_data` in `meta` and no test flag there;
  the plugin reads the flag from `meta.test_mode`, else from the order's `test_mode`, else from the first order item,
  and refuses a delivery when none says it.
- The host forwards the `X-Signature` header to a callback. The signature is the lower case hexadecimal HMAC SHA-256 of
  the raw body, as the signing page's example shows.
- An order carries `subtotal` (before tax), `total` and `tax_inclusive`, as the order object reference lists them. The
  reference does not say whether `custom_price` is the subtotal or the total of an order. The plugin assumes that with
  `tax_inclusive` set to `true` the total is the price, and that with `false` the subtotal is the price and the total
  adds the tax; the sample order of the reference (subtotal 999, tax 200, total 1199) fits the second. If a store
  reports otherwise its orders stay pending, never paid for a wrong amount, so check one test order with tax.
- `refunded_amount` is present on a read order and updated in the answer of a refund. The refund answer carries no
  refund id.
- `checkout_data.email` prefills the e-mail field and `checkout_options.locale` takes the codes listed above, as the
  create checkout reference says. A locale outside the list is never sent, so an unsupported one cannot refuse the
  checkout, but whether the reference list is complete for your store is not checked here. `GET /v1/stores/{id}` carries
  the store `currency` and `GET /v1/variants/{id}` answers a variant of the type `variants`; the store of a custom domain
  and the rate limit of these reads are not stated.
- A refund can be made for the amount asked as long as it does not exceed what is left; whether Lemon Squeezy limits
  refunds by age or by payment method is not stated, and a refusal is raised with its status.
- A failure answer is a JSON:API `errors` list whose `title` is the reason phrase of the HTTP status and whose
  `source.pointer` names the member of the request. Only `Unauthorized` is shown in the reference, so the allow list of
  titles is the standard reason phrases and the allow list of pointers is the members this plugin sends.
- A checkout page is `https://<store>.lemonsqueezy.com/checkout/custom/{id}`, as the reference sample shows. A store
  with a custom domain would be refused, which fails closed.
- `product_options.name` of up to 100 characters, a `redirect_url` that is an `https` address, and `enabled_variants`
  with one variant are accepted.
- The rate limit of the API is not stated on the pages read. The plugin does not pace its calls and raises a 429.
- The plugin store accepts 1000 keys per plugin and refuses a write beyond that, as the host documents.
- The ids of orders grow with time, which the conditional write of `order_created` relies on.
- `checkout_options.discount` set to `false` hides the discount code field, as the create checkout reference says; a
  discount code that is applied some other way still changes the total, and such a payment stays pending because its
  total is not the price of the checkout, so it cannot be reconciled automatically.

## Open items

- The 12 currencies listed are ones a store can have, all with two decimals. Whether the vendor lists more store
  currencies is not verified.
- The documentation pages read for this release carry a banner saying that Lemon Squeezy no longer accepts new sign-ups
  and will shut down on 31 March 2027. Confirm with Lemon Squeezy what that means for your store before you rely on the
  plugin for new payments.
- The tax number of the payer is not sent to the checkout: a valid one can change the tax of the order, which would
  leave the payment pending in a store that includes tax in the price. The billing country is sent (see below).
- Not built, with the reason: a customer portal link (needs a client page, which a payment plugin cannot serve yet),
  webhook events beyond orders, license keys (a fulfilment plugin, not a payment plugin), usage records for metered
  billing (needs a host contract), discount codes (needs a coupon hook in the host), an order list for reconciliation
  (a lost webhook cannot be matched safely without the payer, see below), and a payment cancel (a checkout cannot be
  cancelled through the API; it expires after 24 hours).

### Status of the tracked wishes (issue 9)

Done: Test Connection (`IPluginStatus`), checkout prefill (e-mail, name, language, billing country), the host signal
and the transaction id on refunds (no ledger of orders: every key expires), the advanced store as a requirement, the
tax rule, the reversed state and the currency check. Not built, because the host or the vendor does not allow it
cleanly: the customer portal link (no client page for a payment plugin), usage records (no metered contract), discount
codes (no coupon hook), license keys (a fulfilment plugin), subscriptions (decision below), reconciliation from the
order list (below). Shared helpers for the mode, the API key check and the currency table are still local, because
`PaymentGatewayBase` offers only `GetConfig`; the amount rules stay here because Lemon Squeezy takes whole cents.

### Decision: subscriptions are not used

The host owns the billing cycle and creates every renewal invoice itself. A Lemon Squeezy subscription per client
(`subscriptions`, `subscription-invoices` and their events) would charge the client a second time, once by the vendor
and once by the host, so this plugin takes one-off payments only and the client pays each invoice on its own checkout.
A saved payment method that could be charged outside a subscription is not used: this release did not verify that
such a call exists, which should be confirmed with Lemon Squeezy if automatic charging is wanted.

### Why a lost webhook is not reconciled from the order list

`GET /v1/orders` can be filtered by store and by payer e-mail, but it cannot be filtered by the custom data that names
the host order, and one payer may hold two invoices of the same amount. Matching an order to a checkout by e-mail,
amount and time could credit one invoice with the payment of another, so the plugin does not do it. The checkout carries
no order reference either, and the status call of the host passes no payer. The fix is the host signal in
innovayse/hostpanel-sdk#95.

## Marketplace listing

The cover and three screenshots are in `screenshots/` and ship in the package, each 1600 by 1000 pixels; their editable
SVG sources are in `design/`. Only generic example data is shown.

## Brand assets

The plugin icon, the cover and the screenshots show the official Lemon Squeezy mark, unaltered: the four yellow paths of
the lemon, as the official brand page serves it. The source is the brand page https://www.lemonsqueezy.com/brand, which
shows the mark as
`https://cdn.prod.website-files.com/6347244ba8d63489ba51c08e/6347244ba8d63469e851c0d6_footer%20small%20logo.svg`. The
page's own brand kit download sits behind a checkout, so the mark was taken from the page itself; it was not compared
with the kit. The icon adds only `role="img"` and a `title`; the cover and the screenshots only place and scale the same
paths. The Lemon Squeezy name and logo belong to Lemon Squeezy, LLC and are used here only to identify the service this
plugin connects to; they are not licensed under this repository's license.

## Development

Rules for changing this repository are in [rules/](rules/README.md). Build and test in a container with the repository's
`.editorconfig`; warnings are errors:

```bash
dotnet build -p:NuGetAudit=false
dotnet test --no-build
```

Releases are made only by a maintainer, as described in [rules/plugin.md](rules/plugin.md).
