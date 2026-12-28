# OpenPulse V2

> **Open Source, Self-Hosted API Availability & Latency Monitoring Platform**
>
> Engineered from scratch with **.NET 10**, **PostgreSQL 17**, and **React + TypeScript** — built for security-first self-hosting, clean modular architecture, and zero vendor lock-in.

[![CI](https://github.com/SsB-dvlpr/OpenPulse/actions/workflows/ci.yml/badge.svg)](https://github.com/SsB-dvlpr/OpenPulse/actions/workflows/ci.yml)
[![Version](https://img.shields.io/badge/Version-v2.0.1-brightgreen)](./CHANGELOG.md)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](./LICENSE)
[![Backend](https://img.shields.io/badge/.NET%2010-512BD4)](./docs/01-system-architecture.md)
[![Frontend](https://img.shields.io/badge/React%2019%20%2B%20TypeScript-0284C7)](./docs/adr/ADR-006-react-typescript-tailwind-frontend.md)

---

## Overview

**OpenPulse V2** is a self-hosted HTTP and API monitoring platform for developers and small teams who want to run their own uptime checks and keep their monitoring data on their own infrastructure.

| Field | Value |
| :--- | :--- |
| **Source version** | **[`v2.0.1`](./docs/release-notes-v2.0.1.md)** |
| **Architecture** | Modular Monolith (`OpenPulse.Api`) + Dedicated Background Worker (`OpenPulse.Worker`) |
| **Automated Tests** | **280 tests** (`213` .NET unit + `51` PostgreSQL integration + `16` frontend Vitest) |
| **Deployment** | Single-command 4-container Docker Compose stack (non-root Alpine images + Nginx same-origin reverse proxy) |
| **License** | [MIT License](./LICENSE) |

---

## Key Features (`v2.0.x`)

- **Deterministic HTTP Monitoring:** `GET` and `HEAD` endpoint monitoring with configurable intervals (`>= 60s`) and timeouts (`1–30s`, default `10s`). HTTP `2xx` (`200–299`) = **Up**; all other status codes, timeouts, DNS errors, and network failures = **Down**.
- **Independent Background Monitoring Engine** — `OpenPulse.Worker` uses `PeriodicTimer` to poll PostgreSQL. Each group of checks claims only the monitors it can start immediately with `FOR UPDATE SKIP LOCKED`. The worker discards results if the lease changes.
- **Automated Incident Lifecycle:** Filters transient blips by opening **at most 1** `Open` incident on the **3rd consecutive failure** (enforced in both domain logic and PostgreSQL partial unique index `ux_incidents_monitor_open`) and auto-resolving on the first `2xx` recovery check.
- **Modern Responsive Dashboard:** React 19 + TypeScript + Tailwind CSS v4 SPA with KPI summary cards, empty-state null safety (`—`), Monitor CRUD + Pause/Resume, interactive Recharts response-time trend charts, paginated check & incident history, Light/Dark/System theme, and auto-refresh controls.
- **Notification Extensibility Foundation:** Ships with the `notification_channels` schema and fault-isolated `INotificationDispatcher` boundary (`LoggingNotificationDispatcher` in `v2.0.0`) ready for `v2.1` Email, Discord, Telegram, and Webhook plugins.

---

## Security Highlights

Because monitoring platforms make server-side outbound HTTP requests to user-supplied URLs, OpenPulse V2 is hardened by default:

- **Five-Layer Defense-in-Depth SSRF Protection:** Combines API input validation (`SsrfUrlPreValidator`) with a custom `SocketsHttpHandler.ConnectCallback` that resolves DNS once, validates **every** IPv4/IPv6 address (blocking loopback, RFC 1918 private networks, CGNAT, link-local / cloud metadata `169.254.169.254`, IPv6 ULA, IPv4-mapped IPv6, NAT64, 6to4, embedded credentials, and sensitive internal ports), connects directly to the validated IP (defeating **DNS Rebinding**), and enforces `AllowAutoRedirect = false` + `HttpCompletionOption.ResponseHeadersRead`.
- **Strict Single-User Data Isolation (Anti-IDOR):** Every resource query scopes by the authenticated JWT `sub` claim (`ICurrentUserService`) and returns `404 Not Found` on cross-user access attempts.
- **Modern Session Security:** PBKDF2 password hashing, short-lived `HS256` JWT Bearer tokens held in memory on the SPA, and rotating `HttpOnly` `SameSite=Strict` refresh cookies stored as SHA-256 hashes.
- **API Hardening:** Options-driven ASP.NET Core Rate Limiting (`auth-strict` & `api-general` returning RFC 7807 `429 Too Many Requests` + `Retry-After`), defensive HTTP Security Headers middleware, fail-fast Production secret & CORS validation, and zero sensitive data in structured JSON logs.

---

## Architecture Overview

```text
Browser ──▶ openpulse-frontend (Nginx :8080, non-root)
               ├── Static React 19 + TS SPA (try_files fallback)
               └── Reverse Proxy /api/* & /health* ──▶ openpulse-api (.NET 10, internal :8080)
                                                               │
                                                               ▼
openpulse-worker (.NET 10, non-root, no inbound ports) ──▶ openpulse-postgres (PostgreSQL 17, internal :5432)
```

- **`OpenPulse.Domain`:** Dependency-free rich domain entities, enums, and business invariants.
- **`OpenPulse.Application`:** Use cases, FluentValidation validators, DTOs, SSRF pre-validation, monitoring & incident orchestration.
- **`OpenPulse.Infrastructure`:** EF Core + Npgsql persistence, migrations, JWT/PBKDF2 auth, `SocketsHttpHandler.ConnectCallback` HTTP executor, notification dispatcher.
- **`OpenPulse.Api`:** Minimal API endpoints, RFC 7807 `ProblemDetails`, Rate Limiting, Security Headers, OpenAPI/Swagger, health probes.
- **`OpenPulse.Worker`:** Standalone `BackgroundService` scheduler executing due checks and incident transitions.

---

## Self-Hosted Quick Start (Docker Compose)

Deploy the complete 4-container stack without installing `.NET` or `Node.js` on your host:

```bash
git clone https://github.com/SsB-dvlpr/OpenPulse.git
cd OpenPulse
cp .env.example .env
```

Edit `.env` and set strong random values for `POSTGRES_PASSWORD` and `Jwt__SigningKey` (`>= 32` bytes — Production fails fast if placeholders are left unchanged):

```bash
# Generate secrets (Linux/macOS):
openssl rand -hex 24
openssl rand -base64 48
```

Build and launch the full stack:

```bash
docker compose up -d --build
docker compose ps
```

Open **`http://localhost:8080`** to create your account and add your first HTTP monitor.  
For PowerShell secret generation, TLS/HTTPS reverse proxy setup (Caddy/Traefik/Nginx), structured JSON log inspection, PostgreSQL backups, and upgrades, see [08 — Self-Hosted Deployment Guide](./docs/08-self-hosted-deployment.md).

---

## Local Development Setup

To watch a live outage and recovery without affecting existing monitors, follow the [isolated Docker outage exercise](./tests/manual/README.md).

### Prerequisites
- `.NET 10` SDK
- `Node.js 24 LTS` and `npm`
- `Docker` and `Docker Compose v2`

```bash
# 1. Configure local environment files (.env files are gitignored)
cp .env.example .env
cp frontend/.env.example frontend/.env

# 2. Start PostgreSQL on localhost:5433 using the dev override
docker compose -f docker-compose.yml -f docker-compose.dev.yml up -d postgres

# 3. Apply EF Core database migrations
dotnet ef database update --project src/OpenPulse.Infrastructure --startup-project src/OpenPulse.Api

# 4. Build & run all backend tests (Unit + Testcontainers Integration/Security/Performance)
dotnet build OpenPulse.sln --configuration Release
dotnet test OpenPulse.sln --configuration Release

# 5. Run API & Worker in separate terminals
dotnet run --project src/OpenPulse.Api      # http://localhost:5000 (Swagger: /swagger, Health: /health)
dotnet run --project src/OpenPulse.Worker   # Independent background monitoring engine

# 6. Run Frontend checks and Vite dev server
cd frontend
npm ci
npm run type-check
npm run lint
npm test
npm run dev                                 # http://localhost:5173
```

---

## Documentation Index

### Architecture, Design & Operations
| Document | Description |
| :--- | :--- |
| [00 — PRD & MVP Scope](./docs/00-prd-and-mvp-scope.md) | Product vision, target personas, user stories (`US-01`–`US-08`), `v2.0.0` scope, functional requirements (`FR-01`–`FR-12`), and assumptions. |
| [01 — System Architecture](./docs/01-system-architecture.md) | Modular Monolith + Background Worker topology, layer boundaries, Mermaid diagrams, scheduling, concurrency, incident state machine, and frontend architecture. |
| [02 — Database Design](./docs/02-database-design.md) | PostgreSQL relational schema, constraints, indexing strategy, Mermaid ER diagram, retention policy, and partitioning roadmap. |
| [03 — API Specification](./docs/03-api-specification.md) | RESTful contracts for Auth, Monitors, Check History, Incidents, Dashboard Summary, pagination/filtering, and RFC 7807 `ProblemDetails`. |
| [04 — Security & Threat Model](./docs/04-security-threat-model.md) | Authentication vs. authorization, IDOR prevention, 5-layer SSRF defense-in-depth, rate limiting, CORS, secrets, and safe logging. |
| [05 — Testing Strategy](./docs/05-testing-strategy.md) | Testing pyramid across Unit, Integration (Testcontainers), Worker, and Security suites plus `FR-01`–`FR-12` traceability. |
| [06 — NFR, DevOps & Open Source](./docs/06-nfr-devops-and-opensource.md) | Measurable NFRs, Docker Compose topology, CI design, open-source governance, and delivery roadmap. |
| [07 — Stage 8 Security & Test Report](./docs/07-stage8-security-and-test-report.md) | AppSec audit results, verified `FR-01`–`FR-12` traceability matrix, and locally measured concurrency & query latency benchmarks. |
| [08 — Self-Hosted Deployment Guide](./docs/08-self-hosted-deployment.md) | 4-container Docker Compose production guide, secret generation, Nginx reverse proxy, HTTPS termination, backups, and upgrades. |
| [09 — Release v2.0.0 Checklist](./docs/09-release-v2.0.0-checklist.md) | Verified Go/No-Go release checklist across scope, security, tests, Docker, CI, and documentation. |
| [Release Notes v2.0.0](./docs/release-notes-v2.0.0.md) | Formatted GitHub Release notes for `v2.0.0`. |
| [Release Notes v2.0.1](./docs/release-notes-v2.0.1.md) | Session, monitoring, frontend and Docker fixes, with upgrade instructions. |

### Architecture Decision Records (ADRs)
| ADR | Decision |
| :--- | :--- |
| [ADR-001](./docs/adr/ADR-001-modular-monolith-with-separate-worker.md) | Modular Monolith with Separate Background Worker |
| [ADR-002](./docs/adr/ADR-002-postgresql-and-ef-core.md) | PostgreSQL and Entity Framework Core for Persistence |
| [ADR-003](./docs/adr/ADR-003-authentication-and-authorization.md) | Authentication, Session Management, and Single-User Authorization |
| [ADR-004](./docs/adr/ADR-004-ssrf-defense-in-depth.md) | Defense-in-Depth SSRF Protection Architecture |
| [ADR-005](./docs/adr/ADR-005-monitor-checks-retention-and-partitioning.md) | `monitor_checks` Retention Policy and Future Partitioning Strategy |
| [ADR-006](./docs/adr/ADR-006-react-typescript-tailwind-frontend.md) | React, TypeScript, Vite, and Tailwind CSS Frontend Stack |

---

## Roadmap (`v2.1+`)

`v2.0.0` delivers the complete, hardened core MVP. Planned post-`v2.0.0` milestones:
- **`v2.1.0` — Notification Providers:** Email (SMTP), Discord, Telegram, and signed Webhook alert delivery plugging directly into `INotificationDispatcher` + `notification_channels`.
- **`v2.1.x` — Automated Data Retention:** Scheduled batched cleanup worker for aging `monitor_checks` records.
- **`v2.2+` — Extended Monitoring:** Opt-in custom headers, JSON body assertions, TCP/SSL expiry checks, and public status pages.

See [CHANGELOG.md](./CHANGELOG.md) for the full release history.

Development notes: [v2.1 signed webhook notification increment](./docs/10-v2.1-webhook-notifications.md). This is not a released version.

---

## Contributing, Security & License

- **Contributing:** Read [CONTRIBUTING.md](./CONTRIBUTING.md) and our [Code of Conduct](./CODE_OF_CONDUCT.md) before opening a Pull Request.
- **Security:** Found a vulnerability? Follow the private reporting process in [SECURITY.md](./SECURITY.md) — never open a public issue for security reports.
- **License:** Distributed under the [MIT License](./LICENSE).
