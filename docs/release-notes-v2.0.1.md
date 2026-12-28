# OpenPulse v2.0.1 — Session and monitoring fixes

This patch improves session handling, monitoring under load and Docker startup for self-hosted OpenPulse installations.

## What changed

- Signing out after the access token expires now renews the session once and retries logout. The interface reports connection failures so you can retry.
- Concurrent requests share one browser refresh. The server accepts a rotating refresh cookie only once. Requests from a previous session cannot retry under another account.
- The worker claims only the checks it can start immediately. If a target changes during a check, the old result cannot update its status or trigger an incident.
- Monitor addresses accept uppercase HTTP and HTTPS schemes while preserving the path and query. The worker omits default HTTP client request logs for monitored URLs.
- The latency chart loads when you open monitor details. The initial JavaScript bundle dropped from about 810 KB to 395 KB before compression in local builds.
- Monitors and Incidents now use the same auto-refresh setting as Dashboard and Monitor Details. Choose 15, 30 or 60 seconds, or switch to manual updates.
- Docker builds exclude local frontend configuration and dependencies. The API and worker include the PostgreSQL client’s GSSAPI dependency. OpenAPI now displays the application version.
- Fresh installations use the Compose migration default. Frontend and development database ports now bind to loopback by default.

## Upgrade from v2.0.0

Back up PostgreSQL and keep your existing `.env` file. From the updated source directory, run

```sh
docker compose up -d --build --wait
docker compose ps
curl -fsS http://localhost:8080/health
```

Use your configured port if you changed the default. The patch reuses the existing tables, columns and volume. No database migration is required. If another machine connects directly, set `OPENPULSE_BIND_ADDRESS` to the intended host interface. A reverse proxy on the same machine can continue using `127.0.0.1`.

## Verification

The local suite passed 280 tests across 213 .NET unit tests, 51 PostgreSQL integration tests and 16 frontend tests. TypeScript, lint, Release builds and the three application image builds passed.

A clean Docker installation completed registration, login, session renewal, monitor creation, editing, pause, resume, check history, deletion and sign-out. The browser showed an HTTP 200 result in the latency chart. The upgrade also passed all three health checks with the existing PostgreSQL container.

[Deployment and backup guide](https://github.com/SsB-dvlpr/OpenPulse/blob/v2.0.1/docs/08-self-hosted-deployment.md) · [Changelog](https://github.com/SsB-dvlpr/OpenPulse/blob/v2.0.1/CHANGELOG.md)
