# Changelog

All notable changes to **Tamp.Http** are recorded here.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/);
versions follow [SemVer](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.3.1] - 2026-12-28 - Clients that share an HttpClient each send to their own host

### Fixed

- **Clients sharing one injected `HttpClient` sent every request to the first client's host** (#19). The first client set `HttpClient.BaseAddress`, and all later clients were resolved against it, so their requests went to the wrong host with their own credential, while their `BaseUri` still showed the right URL. Each client now builds the absolute request URI from its own `BaseUri`.
- **An injected `HttpClient` whose `BaseAddress` was already set overrode `baseUri`** (#19). Its `BaseAddress` is now ignored.
- **Injecting an `HttpClient` that had already sent a request threw `InvalidOperationException`** from the constructor (#19).
- **Each client added its `User-Agent` and `Accept` to the shared client's default headers** (#19), so they piled up on every request of every client. They now go on the client's own requests. An injected `HttpClient` is not modified at all, as the README and the 0.2.0 notes already said.
- With a `BaseUri` that has a path, the URL in an error message was wrong for a request path with a leading `/`. It is now the URL the request went to.

### Changed

- **An absolute request URI to another scheme, host or port than `BaseUri` throws `ArgumentException`** and nothing is sent. Before, it was sent with the client's credential. An absolute URI with the same origin still works.

### Who was affected, and what to do

You were affected if you passed one `HttpClient` to two or more clients with different base URLs (`KuduClient` and `ManagementClient`, for example), or passed one with a `BaseAddress` that is not the client's base URL. **The later clients' credentials were sent to the other host: rotate them if that host is not one you trust with them.** After upgrading, sharing works with no change to your code.

A client without an injected `HttpClient` sends the same requests as before, byte for byte. So does the only client on an injected one, except that the client's `User-Agent` and `Accept` can come before other default headers you set on that `HttpClient`, not after them.

If your code read `BaseAddress` or `DefaultRequestHeaders` from the injected `HttpClient` to see what a client had set, read `BaseUri`, or look at the request. A subclass that sends through the protected `Http` property with a relative URI must use the helper methods or `SendRawAsync` instead: an injected `HttpClient` no longer gets a `BaseAddress`.

## [0.3.0] - 2026-11-20 - .NET 11 in, .NET 8 and .NET 9 out

### Changed

- **Multi-targets `net10.0;net11.0`** instead of `net8.0;net9.0;net10.0` ([ADR 0015](https://github.com/tamp-build/tamp/blob/main/docs/adr/0015-target-framework-strategy.md)). .NET 11 shipped 2026-11-10 and .NET 8 and .NET 9 reached end of support the same day; the rule is to add a TFM the day a release ships and drop one the day Microsoft ends its support. `global.json` pins SDK 11.0.100.

  **If you target `net8.0` or `net9.0`, stay on the previous version** — this one carries no assets your project can resolve.

- **`Tamp.*` pinned to 1.21.0**, which carries a SARIF fix worth knowing about if this project's output is read as evidence: before 1.21.0, a SARIF result whose scanner omitted `level` was read as `none` — the least severe value — instead of the declared `warning`, on every runtime before net11 ([tamp#166](https://github.com/tamp-build/tamp/issues/166)).

- **Publishing moved to nuget.org trusted publishing (OIDC).** The `tamp_nuget_api_key` org secret expired 2026-11-01 along with every other pre-2026-08-17 nuget.org key. The publish job now mints a short-lived key from its own OIDC token, so there is no long-lived credential to rotate or leak.

## [0.2.0] — 2026-10-31

TAM-294, from strata-home's nightly post-mortem. A dead network hang surfaced as
*"the configured HttpClient.Timeout of 100 seconds elapsing"*. That message gives the
limit, not the time spent, and it read as "payload too big". The real
`SocketException` only appeared after walking the inner-exception chain.

### Added

- **`TampApiClient.RequestTimeout`**: a per-request limit enforced by the client on every call, including `SendRawAsync`. Defaults to `DefaultRequestTimeout` (100 s). Settable per instance or by a subclass, and accepts `Timeout.InfiniteTimeSpan`. Rejects non-positive values and values beyond `CancelAfter`'s range.
- **`ApiTimeoutException`** (`TaskCanceledException` subclass, inner `TimeoutException`, matching `HttpClient`'s own shape): `RequestMethod`, `RequestUri`, `Elapsed`, `Timeout`, `IsHttpClientTimeout`.
- **`ApiTransportException`** (`HttpRequestException` subclass; original kept as inner, `HttpRequestError` and `StatusCode` preserved): `RequestMethod`, `RequestUri`, `Elapsed`.
- **`ApiException.Elapsed`**: time to the error response.

### Changed

- Every failure message now gives the **elapsed time**, the **endpoint** and the **innermost cause**. The innermost cause is the deepest exception that isn't a cancellation or timeout wrapper; for a `SocketException` it includes the `SocketError` code. When nothing below the wrappers exists, the message says the request was still pending, i.e. a hang rather than an error. Caller cancellation still throws `TaskCanceledException` on the caller's own token, now with the elapsed time.
- A timeout from an injected `HttpClient`'s own `Timeout` is named as such, with the fix: `HttpClient.Timeout = Timeout.InfiniteTimeSpan`, or don't inject the client. Injected clients are never modified.
- A client-owned `HttpClient` now has `Timeout = InfiniteTimeSpan`, so `RequestTimeout` governs. The effective default is unchanged at 100 s.
- HTTP-error messages end with `(after N.N s)`.

## [0.1.2] — 2026-09-27

### Added

- Package now ships XML documentation files (`.xml`) alongside the assembly, so consumers get IntelliSense and API docs. (Mirrors [tamp-build/tamp#3](https://github.com/tamp-build/tamp/pull/50).)


## [0.1.1] - 2026-05-12

### Added

- **`HttpProbe.WaitForHealthy(url, timeout, ...)`** — post-deploy smoke pattern. Polls a URL until a configurable predicate returns true or the timeout elapses. Defaults to 2-second polling and `IsSuccessStatusCode`. Optional overrides: `interval`, `headers`, `isHealthy` predicate (for body-content checks like rejecting `200 OK` with `"status": "degraded"` bodies), `HttpClient` (for self-signed certs / proxies / custom handlers), `CancellationToken`. Throws `TimeoutException` with diagnostic message (last status, attempt count, last transport error) when the budget runs out. Treats `HttpRequestException` and `HttpClient`-side timeouts as transient, retries through them. Companion to the `Tamp.Helm.V3` 0.1.0 cutover surface for SmokeQa targets that follow a Deploy.

## [0.1.0]

### Added

- Initial release. `TampApiClient` abstract base class for typed HTTP-API wrappers (GET/POST/PUT/PATCH/DELETE helpers with JSON serialization). `ApiCredential` + `ApiException` companion types. Auth credentials carrying a `Secret` join the runner's redaction table automatically.
