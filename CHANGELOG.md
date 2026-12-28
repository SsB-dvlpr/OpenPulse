# Changelog

All notable changes to **OpenPulse V2** will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

---

## [Unreleased]

### Planned (`v2.1.0`)
- Add 5-, 15-, 30- and 60-second monitor check presets to the create and edit forms. Support the shorter intervals in API validation, PostgreSQL and the worker.
- External incident notification providers (`Email / SMTP`, `Discord`, `Telegram`, and signed `Webhooks`) plugging into `INotificationDispatcher` and the existing `notification_channels` schema.
- Automated `monitor_checks` retention cleanup worker job.

---

## [2.0.1] - Pending release

### Fixed
- The browser now shares in-flight refresh requests, retries sign-out after token expiry and shows failures that need a retry. A refresh cookie can rotate only once across concurrent requests.
- The worker claims monitors in groups limited by available concurrency and discards results for superseded leases. Probe URLs are excluded from default HTTP client logs.
- Uppercase URL schemes are normalized before storage. Paths and query strings retain their original case.
- PostgreSQL client runtime dependencies and EF Core defaults now match the Docker installation. The frontend build excludes local environment files and host dependencies.
- The OpenAPI document reports the assembly version.

### Changed
- The browser loads the latency chart on demand.
- The Monitors and Incidents lists now follow the auto-refresh setting while the tab is visible.
- The frontend and development database ports bind to loopback by default. The environment template preserves automatic Docker migrations on first start.

## [2.0.0] - 2026-12-22

First stable release of **OpenPulse V2** — an open-source, self-hosted API availability and latency monitoring platform built from scratch on `.NET 10`, `PostgreSQL 17`, and `React + TypeScript`.

### Added

#### Architecture & Domain Persistence
- **Modular Monolith + Separate Background Worker** solution (`OpenPulse.Domain`, `OpenPulse.Application`, `OpenPulse.Infrastructure`, `OpenPulse.Api`, `OpenPulse.Worker`, `OpenPulse.UnitTests`, `OpenPulse.IntegrationTests`).
- Dependency-free rich domain model (`User`, `Monitor`, `MonitorCheck`, `Incident`, `NotificationChannel`) enforcing core monitoring invariants (`GET`/`HEAD` only, `interval >= 60s`, `timeout 1–30s`, `2xx` = Up, 3-consecutive-failure incident threshold).
- Entity Framework Core PostgreSQL schema (`InitialCreate` migration) with `CHECK` constraints, cascade foreign keys, composite time-series index `ix_monitor_checks_monitor_id_checked_at`, and partial unique index `ux_incidents_monitor_open` guaranteeing at most one open incident per monitor.
- Architecture documentation (`docs/00`–`09`) and 6 Architecture Decision Records (`ADR-001`–`ADR-006`).

#### Authentication, Authorization & User Isolation
- Email/password registration (`POST /api/auth/register`), login (`POST /api/auth/login`), token refresh rotation (`POST /api/auth/refresh`), logout revocation (`POST /api/auth/logout`), and profile lookup (`GET /api/auth/me`).
- ASP.NET Core PBKDF2 password hashing, short-lived `HS256` JWT Bearer access tokens, and `HttpOnly` `SameSite=Strict` refresh token cookies stored as SHA-256 hashes.
- Strict single-user ownership isolation across all monitor, check history, incident, and dashboard endpoints (`404 Not Found` anti-enumeration on cross-user access).

#### Monitor Management, Monitoring Engine & Incident Lifecycle
- Complete Monitor CRUD + idempotent Pause/Resume API (`/api/monitors`, `/api/monitors/{id}`, `/pause`, `/resume`, `/checks`) with FluentValidation and RFC 7807 `ProblemDetails` error responses.
- `OpenPulse.Worker` scheduling engine (`MonitorSchedulerService` + `MonitoringCycleRunner`) using `PeriodicTimer`, PostgreSQL `FOR UPDATE SKIP LOCKED` atomic leasing, and bounded `SemaphoreSlim` concurrency.
- Deterministic 3-consecutive-failure incident state machine (opening 1 `Open` incident on the 3rd failure, tracking additional failures without duplicates, and auto-resolving with `resolved_at` on the first `2xx` check).
- Extensible `INotificationDispatcher` boundary with `LoggingNotificationDispatcher` (strict fault isolation after DB commit) and `notification_channels` persistence foundation for `v2.1`.
- Incidents (`/api/incidents`, `/api/monitors/{id}/incidents`) and Dashboard Summary (`/api/dashboard/summary`) APIs with 24-hour rolling uptime and average latency metrics.

#### React + TypeScript + Tailwind Frontend
- Full responsive SPA (`Login`, `Register`, `Dashboard`, `Monitors`, `Create/Edit Monitor`, `Monitor Details`, `Incidents`, `Settings`, `Profile`) built with React 19, TypeScript, Vite, Tailwind CSS v4, TanStack Query, and Recharts.
- In-memory JWT storage with silent HttpOnly refresh retry, RFC 7807 `ProblemDetails` field-level error rendering, Light/Dark/System theme switcher, WCAG-accessible status badges (color + icon + label), empty-state null safety (`—`), and response time area charts.

#### Security Hardening
- Five-layer SSRF defense-in-depth (`SsrfUrlPreValidator` + `SocketsHttpHandler.ConnectCallback`) blocking loopback, RFC 1918 private networks, CGNAT, link-local/cloud metadata (`169.254.169.254`), IPv6 ULA, IPv4-mapped IPv6, NAT64, 6to4, embedded credentials, sensitive internal ports, DNS rebinding, and automatic redirects (`AllowAutoRedirect = false`).
- Options-driven ASP.NET Core Rate Limiting (`auth-strict` and `api-general`) returning HTTP `429 Too Many Requests` with `Retry-After` and RFC 7807 `ProblemDetails`.
- `SecurityHeadersMiddleware` (`X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`, `Permissions-Policy`), `ForwardedHeadersMiddleware`, fail-fast JWT & Production secret validation, and CORS wildcard protection.

#### Testing, Self-Hosted Deployment & CI/CD
- Automated test suites spanning **270 tests**: `212` .NET Unit tests, `49` Testcontainers PostgreSQL 17 Integration/Worker/Security/Performance tests, and `9` Frontend Vitest tests.
- Non-root multi-stage production Dockerfiles (`API`, `Worker`, `Frontend + Nginx`), 4-container self-hosted `docker-compose.yml` with Nginx same-origin reverse proxy, automatic startup migrations (`DATABASE_APPLY_MIGRATIONS_ON_STARTUP`), structured JSON logging, and `docker-compose.dev.yml` local override.
- GitHub Actions CI pipeline (`.github/workflows/ci.yml`) running `backend-ci`, `frontend-ci`, and `docker-build-verify` on every push and pull request to `main`.

[Unreleased]: https://github.com/SsB-dvlpr/OpenPulse/compare/v2.0.0...HEAD
[2.0.1]: https://github.com/SsB-dvlpr/OpenPulse/compare/v2.0.0...v2.0.1
[2.0.0]: https://github.com/SsB-dvlpr/OpenPulse/releases/tag/v2.0.0
