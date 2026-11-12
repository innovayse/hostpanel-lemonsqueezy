# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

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
