# OpenPulse v2.0.0 — Initial Stable Release

We are excited to announce **`v2.0.0`**, the first stable release of **OpenPulse V2** — an open-source, self-hosted HTTP & API monitoring platform engineered from scratch with **.NET 10**, **PostgreSQL 17**, and **React + TypeScript**.

---

## Highlights

- **Self-Hosted in Minutes:** Launch the full 4-container stack (`PostgreSQL 17`, `OpenPulse.Api`, `OpenPulse.Worker`, and `React + Nginx Frontend`) with a single `docker compose up -d --build` command — no `.NET SDK` or `Node.js` required on your server.
- **Deterministic Uptime & Latency Monitoring:** Monitor public `http://` and `https://` endpoints with `GET` or `HEAD`, configurable intervals (`>= 60s`), and strict timeouts (`1–30s`, default `10s`). HTTP `2xx` = **Up**; all other status codes, timeouts, and network failures = **Down**.
- **Independent Background Engine:** `OpenPulse.Worker` claims due monitors atomically with PostgreSQL `FOR UPDATE SKIP LOCKED` and executes checks with bounded concurrency (`SemaphoreSlim`), completely decoupled from API request serving.
- **Noise-Free Incident Lifecycle:** Opens **exactly 1** `Open` incident after **3 consecutive failures** (filtering transient network blips) and auto-resolves on the first successful `2xx` check.
- **Clean, Accessible Web UI:** Responsive React 19 + TypeScript + Tailwind CSS v4 dashboard with Light/Dark/System themes, Recharts response-time trend charts, paginated check & incident history, WCAG-accessible status badges, and RFC 7807 `ProblemDetails` field-level validation feedback.

---

## Architecture & Tech Stack

| Layer | Technology |
| :--- | :--- |
| **Backend API & Worker** | `.NET 10` (Modular Monolith + Dedicated `BackgroundService` Worker), FluentValidation, OpenAPI / Swagger |
| **Database & Persistence** | `PostgreSQL 17`, Entity Framework Core (Npgsql), automated opt-in startup migrations |
| **Frontend SPA** | `React 19`, `TypeScript`, `Vite`, `Tailwind CSS v4`, `TanStack Query`, `Recharts` |
| **Containers & Proxy** | Non-root Alpine multi-stage Dockerfiles, `Nginx 1.27` reverse proxy (same-origin `/api/*` & SPA fallback) |
| **Testing & CI** | `xUnit`, `Testcontainers for .NET`, `Vitest`, `Testing Library`, GitHub Actions CI (`270` automated tests) |

---

## Security Built-In

- **Five-Layer SSRF Defense-in-Depth:** Validates URLs at API input time and enforces connection-time DNS + socket IP/port validation inside `SocketsHttpHandler.ConnectCallback` (blocking loopback, RFC 1918 private ranges, CGNAT, cloud metadata `169.254.169.254`, IPv6 ULA, IPv4-mapped IPv6, NAT64, 6to4, embedded credentials, sensitive internal ports, DNS rebinding, and automatic HTTP redirects).
- **Strict Per-User Isolation (Anti-IDOR):** All resources are scoped to the authenticated JWT `sub` claim with `404 Not Found` anti-enumeration on cross-user access.
- **Hardened API Defaults:** PBKDF2 password hashing, in-memory short-lived JWT access tokens + rotating `HttpOnly` `SameSite=Strict` refresh cookies, ASP.NET Core Rate Limiting (`429 ProblemDetails` + `Retry-After`), defensive HTTP security headers, and fail-fast startup secret validation.

---

## Self-Hosted Quick Start

```bash
git clone https://github.com/SsB-dvlpr/OpenPulse.git
cd OpenPulse
cp .env.example .env
# Set strong random values for POSTGRES_PASSWORD and Jwt__SigningKey (>= 32 bytes)
docker compose up -d --build
```

Open **`http://localhost:8080`** to get started. See [docs/08-self-hosted-deployment.md](./08-self-hosted-deployment.md) for TLS/HTTPS setup, secret generation, backups, and upgrades.

---

## MVP Scope & `v2.1` Roadmap

`v2.0.0` intentionally keeps scope focused and reliable:
- **Included foundation for `v2.1`:** `notification_channels` database schema and fault-isolated `INotificationDispatcher` boundary (structured logging in `v2.0.0`).
- **Planned for `v2.1.0`:** External incident alert providers (**Email / SMTP**, **Discord**, **Telegram**, and signed **Webhooks**) and automated `monitor_checks` retention cleanup.
- **Planned for `v2.2+`:** Custom request headers, JSON body assertions, TCP/SSL checks, and public status pages.

**Full Changelog:** [CHANGELOG.md](../CHANGELOG.md) · **License:** [MIT](../LICENSE)
