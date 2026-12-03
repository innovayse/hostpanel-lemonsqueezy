# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.4.0]

The plugin moves to `Hostpanel.Sdk` 3.19.0 and needs a host of 0.12.0 or later (`minHostVersion`), the first host
release that reads the reversed payment state. The manifest names the SDK it was built against (`sdkPackageVersion`).

### Added

- An order Lemon Squeezy judged `fraudulent` is reported as `Reversed` instead of `Declined`: the gateway itself took
  the payment back with no refund from the host, so the host reverses the payment it recorded and reopens the invoice.
  A `failed` or `refunded` order stays `Declined`, because a refund the host asked for must never read as a reversal.
- The checkout is prefilled with the payer's billing country (`checkout_data.billing_address.country`) when the host
  knows it and it is a two letter ISO 3166-1 code; anything else is left out. The tax number is still not sent.
- A payment or a refund the host states in another currency than the store charges in is refused before any call
  (`PaymentInstruction.Currency`, `RefundInstruction.Currency`); a host that states none is charged as before.

- A retry of the same payment reuses the open checkout instead of creating a second one.
- README section on Lemon Squeezy as merchant of record and how tax relates to the invoice amount.
- Tests that `AcceptsCurrency` accepts only the configured currency.

## [1.3.0]

`minHostVersion` stays 0.8.0, the SDK pin stays 3.11.0 and the manifest capabilities are unchanged.

### Added

- A refund goes straight to the order the host holds. When the refund instruction carries the transaction id, which is
  the order id this plugin reported as paid, the plugin reads that order (`GET /v1/orders/{id}`) and refunds it, without
  reading the checkout for it and without the record the webhook wrote (the checkout is read only to find a journal
  an earlier release may have left). Every check stays: the order must be of the
  configured store and mode, paid, in the configured currency and with readable amounts. Lemon Squeezy does not
  document custom data on an order, so the order cannot be tied back to the checkout there; the host's stored id is
  what ties them. A payment the host holds no order id for is found through the checkout and the webhook record, as
  before.
- When the host offers `IPluginHostPaymentApi`, a webhook for a newly recorded order asks the host to read that payment
  now (`RequestOrderReadAsync`). The webhook still settles nothing. A host that does not offer it, or ignores the
  request, settles the payment by polling as before.
- The checkout is prefilled with the payer's name (`checkout_data.name`) when the host knows it. A name that cannot be
  one is left out, and the name is never logged.

### Changed

- Every key the plugin writes now expires. The order record and the refund journal live 30 days, the longest time the
  host keeps a value. When a payment is created the plugin also remembers its checkout for two days, so the webhook can
  name the checkout to the host. The host's limit of 1000 keys therefore bounds the payment attempts of the last two
  days plus the paid orders and refunds of the last 30 days, no longer the orders of all time.
- The refund journal is kept under the order id (`lsq:refund:{orderId}`) and not in the record of the payment attempt.
  A refund that an earlier release left in flight, with its journal inside the old order record, is still honoured:
  the journal is read from there too, so the refund is not sent a second time (the checkout is read to find that
  record). When that record cannot be looked for because the checkout is unknown or cannot be trusted, the refund is refused as unclear
  and not sent: only a confirmed absence of a journal lets a refund go.
- The plugin needs the advanced plugin store of the host (0.8.0 and later) and refuses to start on a host that only has
  the plain one, instead of falling back to keys that never expire.
- Test Connection counts the checkout hints and the refund journals as well, and its warning describes the new use of
  keys.

### Not done

- The billing country and the tax number are not sent to the checkout. Lemon Squeezy documents both fields but does not
  say that a country may be sent without a postal code, and a tax number can change the tax of the order, which would
  leave the payment pending in a store that includes tax in the price.

### Tests

- Refund by order id, the journal by order and its expiry, the checkout hint, the request to the host and every case
  where it is not made, the name prefill, and the refusal of a store without expiry.

## [1.2.0]

### Changed

- Built on `Hostpanel.Sdk` 3.11.0. `minHostVersion` is now 0.8.0, the first host release that ships `Hostpanel.Sdk` 3.11.0. The plugin no longer carries its own refund overload without a refund id, which on an older host is abstract, so the plugin would fail to load there.

### Removed

- The refund overload without a refund id. It only refused, and the SDK now gives it a default body that refuses the same way, so a refund still needs the host's refund id and nothing is sent without it.

## [1.1.0]

`minHostVersion` is unchanged and the SDK pin stays at 3.7.0.

### Added

- Test Connection (`IPluginStatus`). The admin button reads the configured store (`GET /v1/stores/{id}`) and variant
  (`GET /v1/variants/{id}`) with the key of the mode. A missing setting, a refused key, an outage, an unknown store or
  variant and a store whose currency is not the `currency` setting are reported as unavailable, without the key or
  Lemon Squeezy's text.
- A warning before the plugin store is full. Test Connection counts the keys the plugin holds and reports the plugin as
  degraded from 800 keys, 80 percent of the 1000 the host allows, so the limit of about one thousand paid orders is seen
  before the first order fails. A host whose store cannot list keys says the number is not known.
- The checkout is prefilled with the payer's e-mail address (`checkout_data.email`) when the host knows it, and with the
  language of the instruction (`checkout_options.locale`) when Lemon Squeezy documents it. An address that cannot be one
  is left out. The address is sent only to Lemon Squeezy and is never logged.
- The README records the decision not to use Lemon Squeezy subscriptions, why a lost webhook is not reconciled from the
  order list, what was not built and why, and the shutdown notice shown on the vendor's documentation.

### Changed

- The amount of an order is read the way the order was priced. With the tax inside the price the total must equal the
  price of the checkout, and with tax added on top the subtotal must, so a store that adds tax no longer leaves every
  payment pending. An order that does not say how it was priced stays pending. The refund limit still uses the total.
- `LemonSqueezyCallException` moves from `Domain` to `Application/Exceptions`, because the application layer catches it
  and `Application` may not reference Infrastructure. `LemonSqueezyStoreException` is removed: the plugin store's own
  `PluginStoreQuotaException` is now caught where the webhook answers 503, with the same behaviour.

### Tests

- Test Connection in every outcome, the 80 percent warning, the prefill and its absence, the tax cases of an order, the
  key count, the store and variant reads and the new request members.

## [1.0.2]

A patch release; `minHostVersion` is unchanged.

### Fixed

- The record of an order refunded in full no longer expires after 30 days, which 1.0.1 introduced. The record is what
  answers the retry of the last refund with the same reference, and what a late webhook finds instead of recording the
  order again, so it is kept for good like every other record. A write now never carries a time to live; the conditional
  first write is kept. The cost is that a paid order keeps its key, so the limit of about one thousand paid orders in
  the README applies to refunded orders as well.

### Tests

- A record written for a part refund, a full refund and a webhook has no time to live, and a repeat, a refund retry and
  a refund journal are still answered from the record after the longest time to live the host allows.

## [1.0.1]

Built against `Hostpanel.Sdk` 3.7.0; the pin moves from 3.5.0 to `[3.7.0]`. Nothing changes for the user.

### Changed

- Calls to Lemon Squeezy go through the SDK's `PluginHttp`. The hand written bounded body read, the check of the final
  host and the hand made deadline are gone. A refused or dropped connection arrives as a `PluginHttpException` with
  `PluginHttpFault.Transport`, and the client maps each fault to its own error kind in one place. The deadline now
  covers the sending of a call and the reading of its answer one after the other.
- A 3xx answer is raised as an unexpected status and is not followed, as the redirect rule of the SDK says.
- The first record of an order is written with `SetIfAbsentAsync` when the host's store is an `IPluginStoreAdvanced`,
  so two webhooks for one order can no longer both write it. The plain store is still used on a host without it.
- The record of an order refunded in full is written with a time to live of 30 days, so its key is freed. An order that
  can still be refunded never expires.
- Only the quota failure of the store (`PluginStoreQuotaException`) is wrapped and answered 503. Every other store
  failure is the host's own and is no longer wrapped. The open item about the unknown quota exception is removed from
  the README.

### Tests

- A test for the redirect rule through `PluginHttpContract.AssertRedirectIsNotFollowedAsync`, tests for the expiry and
  the conditional write of the order store, and the fakes now follow the SDK store types. The tests of the deleted body
  read helper are dropped.

## [1.0.0]

The first release; the version in `plugin.json` and the project is 1.0.0, and the release tag is `v1.0.0`.

### Added

- Lemon Squeezy payment gateway plugin published by Innovayse, built against `Hostpanel.Sdk` 3.5.0, manifest version 2.
- Payments through a hosted checkout created for the invoice amount: `custom_price`, the host order number in the custom
  data, the return address, the one variant, an expiry 24 hours ahead and the test flag of the mode. The checkout id is
  the gateway order id, and the payer is sent only to an `https` page on a store name below `lemonsqueezy.com`.
- A webhook on the callback route `POST /webhook` for `order_created` and `order_refunded`. It checks the `X-Signature`
  HMAC SHA-256 of the raw body in constant time, the store and the mode, and records which order belongs to the order
  number of a checkout of the plugin: one deterministic store key per payment attempt, no shared index, a conditional
  write that never puts an older order over a newer one, and a record removed only when the order is found failed or
  fraudulent (a fully refunded order keeps it, so the retry of the last refund answers the same reference). It never
  decides whether a payment is paid.
- A status read that fetches the checkout and the order from the API and reports `Paid` only for a `paid` order whose
  total equals the checkout price, in the configured currency and mode. Without a recorded order a checkout is pending
  until it has expired and an hour has passed, then declined. Anything that does not check out is pending with a
  warning.
- Refunds through `POST /v1/orders/{id}/refund`, never sent twice: the refunded total of the order is compared with the
  host's already refunded amount plus this refund before anything is sent, and the reference is made from the order and
  that total. The host's refund id and the amount are journalled in the order's record before the request, so a retry
  that still sees the old total sends nothing and is refused as unclear; the README says how an administrator settles
  it.
- Status words and event names are read by exact match with the documented spelling, never through an enum name, and the
  raw status is the parsed member name. The currency is matched exactly.
- Failures carry a typed kind with a fixed number. Only the documented client errors 400, 405 and 422 are a refusal that
  clears a refund journal; any other 4xx is an unexpected status. A rate limit, a server fault, a timeout and a broken
  connection are raised and never read as a state. Answers are read only up to 1 MiB, only from `api.lemonsqueezy.com`,
  and a failure repeats only an error title and source pointer from an allow list. No inner exception is kept.
- The request timeout runs on an injected clock, and the tests drive a fake one.
- Separate test and live mode keys, stores and variants, one webhook signing secret, and a refusal of the same key for
  both modes, all before any call. Secrets are never logged or put in a message.
- Typed settings with English, Russian and Armenian texts, including the mode labels.
- A checkout that Lemon Squeezy does not know is declined, and a refusal other than a missing checkout is raised; the
  other mode's key is never tried. A failure of 401 or 403 has its own kind, `Unauthorized`.
- A checkout hides the discount code field, and a payment is not started while the webhook signing secret, which the
  manifest requires, is missing.
- The plugin icon, the cover and the screenshots show the official Lemon Squeezy mark from the brand page, unaltered,
  with only `role="img"` and a `<title>` added to the icon.
- Marketplace listing: a cover and three screenshots in `screenshots/`, with their SVG sources in `design/`, shipped in
  the package. `PluginListingTests` pins the tags, the images and their 1600 by 1000 size.
- Unit tests over a fake HTTP handler, a fake plugin store and a fake clock, a layer architecture test, the house rules
  in `rules/`, `ci.yml` and a signed `release.yml`.
