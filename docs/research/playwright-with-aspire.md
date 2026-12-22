# Playwright against the Aspire stack

Research for [issue #14](https://github.com/goranzr85/modular-monolith/issues/14), written 2026-12-22. It states facts, limits and options; it does not pick a design.

How claims are marked:

- **Documented**: the linked official page or source says so. Aspire source links point at tag `v13.4.6`, the version pinned here. The aspire.dev pages describe the current release and may mention newer features.
- **Repo**: read in this repository.
- **Inferred**: a conclusion from the two above. Nothing was started or run for this note.

## Summary

1. **Starting the stack.** `Aspire.Hosting.Testing` and running the AppHost as a process can both start everything. `docker-compose.yml` cannot today: it has no Keycloak, API or client.
2. **Fixed ports are required as the code stands.** The testing builder randomizes ports by default, but the client, the CORS policy and the Keycloak realm all hard-code addresses. `DcpPublisher:RandomizePorts=false` restores 4200, 7089 and 8080, and limits a machine to one running stack.
3. **.NET or TypeScript.** Both drive the browser equally. .NET fits the xUnit projects and `Aspire.Hosting.Testing`; TypeScript has the fuller test runner (web server start, setup projects, retries, HTML report).
4. **Signing in.** `keycloak-js` keeps tokens in memory, so saved state cannot hold them. Saving Keycloak's cookies should still skip the login form. The committed realm has no human users, no permission roles and no redirect URI for port 4200, so no automated login can work until that is seeded.
5. **Data.** A hosted runner starts empty, so persistence does not matter there. Locally it does: a test run from the same checkout resolves to the same persistent containers and volumes as development.
6. **HTTPS.** Without a trusted development certificate, Aspire serves Keycloak over plain HTTP, while the client is hard-coded to `https://localhost:8080`. CI must run `dotnet dev-certs https --trust` before the AppHost starts. Playwright's `ignoreHTTPSErrors` alone does not fix this.
7. **Run time.** Not measured. The current CI job takes about 2 minutes, and the stack adds roughly 720 MB of compressed images plus browser, npm and startup time.

## 1. Starting the stack

### Option A: `Aspire.Hosting.Testing`

Documented:

- It launches the AppHost on a background thread, with resources as separate processes, disables the dashboard and randomizes proxied ports. Disposing cleans up the app's resources. Services inside the API cannot be mocked through DI, only influenced by configuration or environment variables. ([overview](https://aspire.dev/testing/overview/))
- One AppHost can be shared by many tests. Arguments passed to `CreateAsync` reach AppHost configuration; the docs use a `UseVolumes=false` switch as the example. ([manage the AppHost](https://aspire.dev/testing/manage-app-host/))
- A test can add environment variables to a resource before building. ([advanced scenarios](https://aspire.dev/testing/advanced-scenarios/))
- The CI page uses `ubuntu-latest` with `dotnet test`, and advises explicit timeouts, for example 5 minutes in CI. ([testing in CI](https://aspire.dev/testing/testing-in-ci/))
- The builder reads the AppHost's launch settings, so `DOTNET_ENVIRONMENT=Development` applies. ([source](https://github.com/microsoft/aspire/blob/v13.4.6/src/Aspire.Hosting.Testing/DistributedApplicationFactory.cs))

Limits: it is a .NET library, so a TypeScript suite would need a .NET wrapper around it. The package is not in `Directory.Packages.props` yet.

### Option B: the AppHost as a process

- `dotnet run --project src/modular-monolith.AppHost` works from any test language (repo: this is the README's command).
- The Aspire CLI adds `aspire start`, which returns once the AppHost is stable (120 s default, `ASPIRE_CLI_START_TIMEOUT`), and `aspire wait <resource>` for CI scripts. The CLI is a separate install. ([start](https://aspire.dev/reference/cli/commands/aspire-start/), [wait](https://aspire.dev/reference/cli/commands/aspire-wait/))
- Playwright Test can launch a command itself through `webServer`, poll a URL and reuse a running server locally. Its default timeout is 60 s, and by default it force-kills the process group at the end. ([web server](https://playwright.dev/docs/test-webserver))

Limit (inferred): a forced kill, or a persistent lifetime, can leave containers behind. That is harmless on a discarded runner but not on a laptop.

### Option C: docker compose

Repo: `docker-compose.yml` has only Postgres (database `mydatabase`), pgAdmin and RabbitMQ on port 5673. The API reads connection strings named `eshop` and `rabbitmq` and resolves Keycloak by service name. Using compose means adding Keycloak, the API, the client and that configuration, then maintaining a second description of the system beside `AppHost.cs`.

### Readiness, for every option

- Repo: `modular-webapi` has no health check in `AppHost.cs`, and the API applies migrations before it listens.
- Documented: a resource with no health check counts as healthy once it is running. ([aspire wait](https://aspire.dev/reference/cli/commands/aspire-wait/))
- Inferred: "healthy" can be reported before the API or `ng serve` answers. Poll `https://localhost:7089/health` (mapped in Development only) and `http://localhost:4200`, or add health checks to the AppHost.

## 2. Playwright for .NET or TypeScript

| | .NET | TypeScript |
| --- | --- | --- |
| Browser features | Same underlying implementation ([languages](https://playwright.dev/docs/languages)) | Same |
| Runner | Base classes for MSTest, NUnit, xUnit and xUnit v3 ([runners](https://playwright.dev/dotnet/docs/test-runners)) | Own runner with parallelization, HTML report and automatic tracing ([languages](https://playwright.dev/docs/languages)) |
| Fit with this repo | `Microsoft.Playwright.Xunit` targets xUnit 2 (its 1.61.0 package depends on `xunit.extensibility.core` 2.8.0); the repo uses 2.9.3 | `client/` already has npm, TypeScript and Vitest |
| Starting Aspire | In process, Option A | As a process, Option B |
| Login once, reuse | `StorageStateAsync`; the fixture is ours to write ([auth](https://playwright.dev/dotnet/docs/auth)) | Setup projects and per-worker accounts are documented patterns ([auth](https://playwright.dev/docs/auth)) |
| Retries | Not described in the .NET runner page | Built in, off by default ([retries](https://playwright.dev/docs/test-retries)) |
| Direct database access | Npgsql and EF Core are already here | Needs a Node Postgres client |
| Parallel default | xUnit runs classes in parallel | Worker processes; the docs recommend 1 worker in CI ([CI](https://playwright.dev/docs/ci)) |

Both had release 1.66.1 on 2026-12-18 ([.NET](https://github.com/microsoft/playwright-dotnet/releases), [Node](https://github.com/microsoft/playwright/releases)).

Inferred: a .NET project added to `modular-monolith.sln` would also run in the existing `dotnet test modular-monolith.sln` step unless it is filtered out. A TypeScript suite needs its own CI step and does not appear in the current `.trx` report.

## 3. Signing in through Keycloak

What must exist first (repo):

- The realm export has only a service-account user. Its `eshop-public` client allows only `https://localhost:7089` as redirect URI and web origin.
- `client/README.md` describes adding port 4200, the permission roles and test users by hand. A fresh CI runner has none of that.

Ways to seed it:

- Extend the realm JSON. Realm import supports environment-variable placeholders, which can keep passwords out of the file. ([import and export](https://www.keycloak.org/server/importExport))
- Import a separate test realm file in test runs only.
- Create users and roles through the [Admin REST API](https://www.keycloak.org/docs-api/latest/rest-api/index.html), which Aspire's docs also suggest for seeding ([Keycloak integration](https://aspire.dev/integrations/security/keycloak/)).

Limit, documented: startup import is **skipped if the realm already exists**. ([import](https://www.keycloak.org/server/importExport)) Because the AppHost keeps Keycloak data in a volume, an edited realm file has no effect on a machine that has already imported it.

Reusing the session:

- Playwright can save cookies and local storage and start each test from them. IndexedDB is opt-in and session storage is not covered. The file must not be committed. ([auth](https://playwright.dev/docs/auth))
- `keycloak-js` stores access and refresh tokens in memory only. ([JavaScript adapter](https://www.keycloak.org/securing-apps/javascript-adapter))
- Inferred: saved state carries Keycloak's session cookies, not tokens. On load, `check-sso` or the route guard's `login()` gets new tokens from that session without a login form, at the cost of an extra round trip per test.
- The client uses silent `check-sso`, which depends on third-party cookies and falls back to a full redirect when they are blocked. ([JavaScript adapter](https://www.keycloak.org/securing-apps/javascript-adapter)) Which path Playwright's Chromium takes here is unconfirmed.
- The realm ends idle sessions after 30 minutes and all sessions after 10 hours (repo), so state should be created per run, not kept.
- Playwright advises separate accounts when parallel tests change server-side state. ([auth](https://playwright.dev/docs/auth)) Here that suggests at least one shopper per worker, plus an operator.

Getting a token without the UI: `eshop-public` has direct access grants enabled (repo), so a password request would return a token for API-level setup. Keycloak's docs say this flow must not be used under current OAuth security practice. ([grant types](https://www.keycloak.org/securing-apps/oidc-layers)) It would also not sign the browser in, because it does not set the browser's session cookies (inferred).

## 4. Isolating or resetting data

How persistence behaves:

- Persistent containers are reused and are not removed when the AppHost stops; they are recreated if their configuration changes. ([resource lifetimes](https://aspire.dev/app-host/resource-lifetimes/))
- Their names, and default volume names, use a hash of the AppHost **path**. ([name generator](https://github.com/microsoft/aspire/blob/v13.4.6/src/Aspire.Hosting/Dcp/DcpNameGenerator.cs), [volume names](https://github.com/microsoft/aspire/blob/v13.4.6/src/Aspire.Hosting/VolumeNameGenerator.cs), [hash](https://github.com/microsoft/aspire/blob/v13.4.6/src/Aspire.Hosting/DistributedApplicationBuilder.cs))
- Inferred: tests started from the same checkout use the developer's own database, broker and Keycloak data, even with random ports. A different git worktree gets separate ones.
- Inferred: a hosted runner is a new machine each time, so its volumes start empty.

Options for separating test data from development data:

| Option | Effect | Limit |
| --- | --- | --- |
| AppHost switch that skips volumes and uses session lifetime in tests | Clean stack per run; the pattern is in Aspire's docs | Needs an `AppHost.cs` change; every local run pays full startup |
| Remove the volume and lifetime annotations from the test builder | No AppHost change | Option A only; not shown in the docs for this purpose |
| Set `AppHostSha` configuration | Different container and volume names | Seen only in source, commented as for tests; unsupported and untested here |
| Run from another worktree | Separate names automatically | Fixed ports still clash with a running development stack |

Options for separating tests from each other:

| Option | Effect | Limit |
| --- | --- | --- |
| Unique data per test (new customer, product, order) | No reset, parallel-friendly | Lists grow; assertions must search for their own records |
| Truncate with [Respawn](https://github.com/jbogard/Respawn), which supports Postgres and include/exclude lists | Fast, same stack | Must keep each schema's `__EFMigrationsHistory`; must cover Marten's tables in `Warehouse`; not safe while tests run in parallel |
| Drop and recreate the database | Fully clean | The API migrates only at startup, so it must restart |
| New stack per test or class | Strongest isolation | Slowest; fixed ports allow only one at a time |

Asynchronous work complicates any reset (inferred). Outbox and inbox jobs poll every 10 seconds (repo), so a message from one test can arrive after a reset. A reset would also have to consider RabbitMQ queues and Keycloak users. Tests must wait on visible outcomes, and each outbox or inbox hop can add up to about 10 seconds.

## 5. Ports, certificates and run time

### Fixed ports

| Port | Fixed by (repo) |
| --- | --- |
| 4200 | `AppHost.cs`, and the API's CORS origins |
| 7089 | API launch settings, the client environment files and the realm's redirect URI |
| 8080 | `AppHost.cs` and the client environment files |

- With `DcpPublisher:RandomizePorts` on, a proxied endpoint's fixed port is dropped. ([source](https://github.com/microsoft/aspire/blob/v13.4.6/src/Aspire.Hosting/Dcp/DcpExecutor.cs)) `aspire run --isolated` also randomizes ports. ([run](https://aspire.dev/reference/cli/commands/aspire-run/))
- Inferred: random ports would break sign-in and API calls, because the client's addresses are compiled in. Supporting them needs runtime client configuration, configurable CORS and dynamic redirect URIs.
- Aspire's docs warn that fixed ports conflict when test instances run in parallel. ([testing in CI](https://aspire.dev/testing/testing-in-ci/)) Separate CI jobs do not conflict, since each has its own machine (inferred).

### HTTPS development certificate

- Keycloak's endpoint becomes HTTPS only when Aspire has a TLS certificate for it. ([Keycloak source](https://github.com/microsoft/aspire/blob/v13.4.6/src/Aspire.Hosting.Keycloak/KeycloakResourceBuilderExtensions.cs)) By default Aspire uses only a **trusted** development certificate. ([certificate source](https://github.com/microsoft/aspire/blob/v13.4.6/src/Aspire.Hosting/DeveloperCertificateService.cs))
- The client expects `https://localhost:8080` (repo). Without trust, Keycloak answers in HTTP there and sign-in fails (inferred).
- On Linux, `dotnet dev-certs https --trust` covers .NET, OpenSSL and browser stores. OpenSSL clients also need `SSL_CERT_DIR` to include `~/.aspnet/dev-certs/trust`, and browser trust needs `certutil`. ([ASP.NET Core docs](https://learn.microsoft.com/aspnet/core/security/enforcing-ssl))
- Aspire's own Linux CI runs that command and accepts exit code 4, partial trust. ([workflow](https://github.com/microsoft/aspire/blob/v13.4.6/.github/workflows/run-tests.yml))
- The Ubuntu 24.04 runner image includes `libnss3-tools`, the package that provides `certutil`. ([image contents](https://github.com/actions/runner-images/blob/main/images/ubuntu/Ubuntu2404-Readme.md)) The tool only updates a Chromium store that already exists. ([source](https://github.com/dotnet/aspnetcore/blob/v10.0.0/src/Shared/CertificateGeneration/UnixCertificateManager.cs)) Whether a fresh runner has one is unconfirmed.
- Playwright's `ignoreHTTPSErrors` context option makes the browser accept the certificate regardless. ([API](https://playwright.dev/docs/api/class-browser#browser-new-context-option-ignore-https-errors)) It does not make Keycloak serve HTTPS or help the API trust Keycloak.

### Runner and tools

- The repository is public, so standard Linux runners have 4 CPUs, 16 GB RAM and 14 GB of storage. ([runners](https://docs.github.com/en/actions/reference/runners/github-hosted-runners)) A job may run for up to 6 hours. ([limits](https://docs.github.com/en/actions/reference/limits))
- The image has Docker and Node 22.23.5 (image 20261129.29.1), which satisfies the client's Angular CLI requirement of `^22.22.3`. ([image contents](https://github.com/actions/runner-images/blob/main/images/ubuntu/Ubuntu2404-Readme.md))
- `install --with-deps --only-shell` avoids downloading full Chromium. ([browsers](https://playwright.dev/docs/browsers)) Caching browsers is not recommended, because restoring takes about as long as downloading. ([CI](https://playwright.dev/docs/ci))
- Anonymous Docker Hub pulls are limited to 100 per 6 hours per IP address. ([Docker](https://docs.docker.com/docker-hub/usage/pulls/)) How that applies to shared runner addresses is unconfirmed.
- The API needs `Stripe:SecretKey` to charge cards, and the host always registers the real gateway (repo). A full order test needs a test key or a way to select a fake gateway.

### Expected run time

Known:

- Three recent CI jobs took 1m48s, 1m54s and 2m02s, with the test step at 47 to 62 seconds ([Actions history](https://github.com/goranzr85/modular-monolith/actions)).
- Compressed linux/amd64 image sizes, read from the registries for the tags Aspire 13.4.6 uses:

| Image | Size |
| --- | --- |
| Keycloak 26.6 | 266 MB |
| pgAdmin 9.15.0 | 176 MB |
| Postgres 18.3 | 162 MB |
| RabbitMQ 4.3-management | 119 MB |
| Total | about 723 MB |

pgAdmin is not needed by the tests, so leaving it out would save 176 MB.

Not known: startup time of the stack, `npm install`, browser installation, the first `ng serve` build, and the tests themselves. One trial workflow run would settle these. Until then any total is a guess.

## Not confirmed

- That the stack starts and a login completes on `ubuntu-latest`; nothing was run.
- Whether partial certificate trust is enough for both Aspire's HTTPS choice and the API's calls to Keycloak.
- Whether silent `check-sso` works in Playwright's Chromium between `http://localhost:4200` and `https://localhost:8080`, or falls back to a redirect.
- Whether switching between fixed and random ports makes Aspire recreate a persistent container.
- Total run time.

## Questions for the design tickets

1. May `AppHost.cs` get a test mode (no volumes, session lifetime, no pgAdmin, health checks)?
2. Where do test users, roles and the port 4200 redirect come from: the main realm file, a test realm or the Admin API? The README's manual setup could disappear with the first.
3. How is the fake payment gateway selected when the API runs as a separate process? DI replacement is not available.
4. Should end-to-end tests run on every pull request, or in a separate job or schedule?
5. Should the outbox and inbox polling interval be configurable, so tests do not wait up to 10 seconds per hop?
