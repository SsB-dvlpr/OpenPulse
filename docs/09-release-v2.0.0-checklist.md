# 09 — OpenPulse V2 (`v2.0.0`) Go/No-Go Release Checklist

**Release Version:** `v2.0.0` (Initial Stable Release)  
**Release Date:** `2026-12-22`  
**License:** MIT License (`LICENSE`)  
**Related Documents:** [CHANGELOG.md](../CHANGELOG.md) · [Release Notes v2.0.0](./release-notes-v2.0.0.md) · [Stage 8 Security & Test Report](./07-stage8-security-and-test-report.md)

---

## 1. Functional Scope (`FR-01` – `FR-12`)

- [x] **FR-01 / FR-02 (Auth & Sessions):** Registration (`201`, case-insensitive `409` duplicate rejection), PBKDF2 password hashing, login (`200`), HS256 JWT Bearer + rotating `HttpOnly` `SameSite=Strict` refresh cookie, logout revocation (`204`), and `/api/auth/me` verified.
- [x] **FR-03 (Strict User Isolation):** Single-user ownership enforced across all queries and commands; cross-user direct object access returns `404 Not Found`.
- [x] **FR-04 / FR-05 / FR-06 (Monitors CRUD & Pause/Resume):** `GET`/`HEAD` only, `interval >= 60s`, `timeout 1–30s` (default `10s`), pagination/filtering, cascade delete, idempotent pause & resume verified.
- [x] **FR-07 / FR-08 / FR-09 (Monitoring Engine & SSRF):** `OpenPulse.Worker` `PeriodicTimer`, PostgreSQL `FOR UPDATE SKIP LOCKED` leasing, bounded `SemaphoreSlim` concurrency, 5-layer SSRF protection (`ConnectCallback` + `AllowAutoRedirect = false`), strict `2xx` = Up classification, paginated check history verified.
- [x] **FR-10 (Incident Lifecycle):** Opens exactly 1 `Open` incident on the 3rd consecutive failure (enforced in domain + PostgreSQL partial unique index `ux_incidents_monitor_open`), avoids duplicate open incidents, auto-resolves on first `2xx` check.
- [x] **FR-11 (Dashboard Summary):** Aggregated monitor counts, active incidents, 24h uptime %, 24h avg latency, recent checks/incidents, and null-safe empty state (`—`) verified.
- [x] **FR-12 (Notification Foundation):** `notification_channels` table + fault-isolated `INotificationDispatcher` (`LoggingNotificationDispatcher`) verified; 3rd-party alert delivery cleanly deferred to `v2.1.0`.

---

## 2. Security Audit & Hardening

- [x] SSRF defense-in-depth verified at both API input validation (`POST`/`PUT`) and Worker socket connection layer (`ConnectCallback`) covering IPv4/IPv6 loopback, private RFC 1918, CGNAT, link-local / cloud metadata (`169.254.169.254`), IPv6 ULA, IPv4-mapped IPv6, NAT64, 6to4, embedded credentials, sensitive internal ports, and non-`http`/`https` schemes.
- [x] 401 enforcement verified for missing, tampered-signature, and expired JWT tokens across all 13 protected routes.
- [x] Complete cross-user IDOR isolation matrix verified across all monitor, check, incident, and dashboard endpoints.
- [x] Options-driven Rate Limiting (`auth-strict` & `api-general`) verified returning HTTP `429 Too Many Requests` + `Retry-After` + RFC 7807 `ProblemDetails`.
- [x] Defensive HTTP Security Headers (`X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `Permissions-Policy`) verified on success and error responses.
- [x] Fail-fast startup validation verified for missing/weak `< 32`-byte JWT signing keys, placeholder Production secrets, and wildcard CORS with credentials.
- [x] Logging audit confirmed zero passwords, tokens, or connection string secrets written to logs.

---

## 3. Automated Testing & Build Quality

- [x] `dotnet build OpenPulse.sln --configuration Release` -> **0 warnings, 0 errors**.
- [x] `OpenPulse.UnitTests` (`Release`) -> **212 / 212 passed**.
- [x] `OpenPulse.IntegrationTests` (`Release`, Testcontainers PostgreSQL 17) -> **49 / 49 passed** (includes Persistence, API, Worker, Security, Rate Limiting, and Concurrency/Query Performance suites).
- [x] Frontend `npm run type-check` (`tsc --noEmit`) -> **0 errors**.
- [x] Frontend `npm run lint` (`oxlint`) -> **0 warnings, 0 errors**.
- [x] Frontend `npm test` (`Vitest`) -> **9 / 9 passed**.
- [x] Frontend `npm run build` (`vite build`) -> clean production bundle.
- [x] **Grand Total Automated Tests:** **270 / 270 passing**.

---

## 4. Containerization, Deployment & CI/CD

- [x] Non-root multi-stage Dockerfiles created and verified for `OpenPulse.Api`, `OpenPulse.Worker`, and `frontend` (Nginx 1.27 Alpine).
- [x] Live 4-container `docker compose` smoke test verified (`postgres`, `api`, `worker`, `frontend` all healthy; automatic EF Core startup migrations applied cleanly; `GET /`, `GET /dashboard` SPA fallback, and `GET /health` returned HTTP `200` through Nginx; structured JSON logs confirmed).
- [x] GitHub Actions CI pipeline (`.github/workflows/ci.yml`) verified green on GitHub (`backend-ci`, `frontend-ci`, `docker-build-verify`) with least-privilege `contents: read` permissions.

---

## 5. Open-Source Governance, Versioning & Hygiene

- [x] `LICENSE` (MIT License) committed at repository root.
- [x] `CONTRIBUTING.md`, `CODE_OF_CONDUCT.md` (Contributor Covenant v2.1), `SECURITY.md`, and `CHANGELOG.md` (Keep a Changelog / SemVer) committed.
- [x] `.github/ISSUE_TEMPLATE/` (`bug_report.yml`, `feature_request.yml`, `config.yml`) and `.github/pull_request_template.md` committed.
- [x] Release version `2.0.0` aligned across `.NET` project files (`<Version>2.0.0</Version>`) and `frontend/package.json`.
- [x] Relative Markdown links audited across `README.md`, community docs, and `docs/` with zero broken links.
- [x] Zero secrets, `.env` files, `bin/`, `obj/`, `node_modules/`, `dist/`, or unresolved placeholder markers in tracked files.

**Release Decision:** **GO — Approved for `v2.0.0` annotated tag and publication.**
