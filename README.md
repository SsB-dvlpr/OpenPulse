# OpenPulse V2

> **Open Source, Self-Hosted API Monitoring Platform**
>
> Built from scratch with **.NET 10 LTS**, **PostgreSQL**, and **React + TypeScript** — engineered with security-first defaults, clean modular architecture, and zero vendor lock-in.

[![Stage](https://img.shields.io/badge/Stage-9%20%7C%20Deployment%20%26%20CI%2FCD%20(Completed)-brightgreen)](./docs/06-nfr-devops-and-opensource.md#5-stage-010-delivery-roadmap)
[![CI](https://github.com/SsB-dvlpr/OpenPulse/actions/workflows/ci.yml/badge.svg)](https://github.com/SsB-dvlpr/OpenPulse/actions/workflows/ci.yml)
[![Target Release](https://img.shields.io/badge/Target%20Release-v2.0.0-informational)](./docs/00-prd-and-mvp-scope.md)
[![Stack](https://img.shields.io/badge/.NET%2010%20LTS%20%7C%20PostgreSQL%20%7C%20React%20%2B%20TS-512BD4)](./docs/01-system-architecture.md)

---

## Project Vision

OpenPulse V2 is a clean-slate, self-hosted API uptime and latency monitoring platform designed for individual developers, indie hackers, students, and small engineering teams who want full control over their monitoring infrastructure without SaaS subscriptions or opaque telemetry pipelines.

OpenPulse V2 starts directly at **`v2.0.0`** as a greenfield architecture. Every architectural decision prioritizes:

- **Simplicity without shortcuts:** A well-structured Modular Monolith paired with a dedicated Background Worker — avoiding unnecessary microservice overhead while keeping API serving and monitoring execution cleanly separated.
- **Security by design:** Defense-in-depth SSRF protection at the socket connection layer, strict per-user data isolation, and zero secrets committed to source control.
- **Self-hostable in minutes:** Reproducible local and production deployment via Docker Compose.
- **High engineering standards:** Explicit Architecture Decision Records (ADRs), automated unit, integration (Testcontainers), worker, and security test suites.

---

## Current Project Status

| Field | Value |
| :--- | :--- |
| **Current Stage** | **Stage 9: Deployment & CI/CD (Completed)** |
| **Target First Stable Release** | `v2.0.0` |
| **Completed Foundation** | Production-ready self-hosted OpenPulse V2 stack: non-root multi-stage Dockerfiles (`API`, `Worker`, `Frontend + Nginx`), single-command 4-container Docker Compose deployment with automatic startup migrations & structured JSON logging, GitHub Actions CI (`backend-ci`, `frontend-ci`, `docker-build-verify`), SSRF defense-in-depth, Rate Limiting, Security Headers, and **270 automated tests** (212 .NET Unit + 49 Testcontainers Integration/Security/Performance + 9 Frontend Vitest) |
| **License** | MIT (see [Open Source Strategy](./docs/06-nfr-devops-and-opensource.md#4-open-source-strategy)) |

---

## Self-Hosted Quick Start (Docker Compose)

Deploy the complete 4-container stack (**PostgreSQL 17**, **OpenPulse API**, **OpenPulse Worker**, and **React + Nginx Frontend**) without installing `.NET` or `Node.js` on your server:

```bash
git clone https://github.com/SsB-dvlpr/OpenPulse.git
cd OpenPulse
cp .env.example .env
# Edit .env and set strong random values for POSTGRES_PASSWORD and Jwt__SigningKey (>= 32 bytes)
docker compose up -d --build
docker compose ps
```

Open **`http://localhost:8080`** (Nginx serves the SPA and reverse-proxies `/api/*` and `/health` to the internal API container).  
For secret generation commands, HTTPS/TLS reverse proxy setup (Caddy/Traefik/Nginx), backups, and upgrades, see [08 — Self-Hosted Deployment Guide](./docs/08-self-hosted-deployment.md).

---

## Local Development Quick Start

### Prerequisites
- `.NET 10` runtime/SDK (or newer SDK targeting `net10.0`)
- `Node.js` (LTS) and `npm`
- `Docker` and `Docker Compose`

### 1. Configure Environment Variables
```bash
cp .env.example .env
```
*(On Windows PowerShell: `Copy-Item .env.example .env` — adjust local values if needed; `.env` is ignored by Git.)*

### 2. Start PostgreSQL via Docker Compose (Local Dev Override)
```bash
docker compose -f docker-compose.yml -f docker-compose.dev.yml up -d postgres
docker compose ps
```

### 3. Apply EF Core Database Migrations
```bash
# Apply existing migrations to local PostgreSQL
dotnet ef database update --project src/OpenPulse.Infrastructure --startup-project src/OpenPulse.Api

# (When adding future schema changes)
dotnet ef migrations add <MigrationName> --project src/OpenPulse.Infrastructure --startup-project src/OpenPulse.Api --output-dir Persistence/Migrations
```

### 4. Build & Run Backend Tests (Unit + Testcontainers PostgreSQL Integration)
```bash
dotnet build OpenPulse.sln
dotnet test OpenPulse.sln
```

### 5. Run Backend API & Worker (in separate terminals)
```bash
# Terminal 1 — ASP.NET Core Web API (http://localhost:5000, Swagger at /swagger, health at /health)
dotnet run --project src/OpenPulse.Api

# Terminal 2 — Independent Background Worker
dotnet run --project src/OpenPulse.Worker
```

### 6. Run Frontend (React + TypeScript + Vite + Tailwind CSS)
```bash
cd frontend
cp .env.example .env # (PowerShell: Copy-Item .env.example .env)
npm install
npm run type-check
npm run lint
npm test
npm run build
npm run dev
```
Open `http://localhost:5173` for the full OpenPulse V2 web application (Register, Login, Dashboard, Monitors CRUD + Pause/Resume, Monitor Details with Recharts latency graph, Incidents, Settings with Light/Dark/System theme & auto-refresh, and Profile), or `http://localhost:5000/swagger` for interactive OpenAPI / Swagger UI testing.

### Implemented API Endpoints (Stages 4–6 — Complete Backend MVP)
- **Auth:** `POST /api/auth/register`, `POST /api/auth/login`, `POST /api/auth/refresh`, `POST /api/auth/logout`, `GET /api/auth/me`
- **Monitors & History (Authenticated & User-Isolated):** `POST /api/monitors`, `GET /api/monitors`, `GET /api/monitors/{id}`, `PUT /api/monitors/{id}`, `POST /api/monitors/{id}/pause`, `POST /api/monitors/{id}/resume`, `DELETE /api/monitors/{id}`, `GET /api/monitors/{id}/checks`
- **Incidents & Dashboard (Authenticated & User-Isolated):** `GET /api/incidents`, `GET /api/monitors/{id}/incidents`, `GET /api/dashboard/summary`
- **Health:** `GET /health`, `GET /health/live`

### Incident Lifecycle & Notification Extensibility
- **3-Consecutive-Failure Threshold:** 1–2 transient failures update monitor state without opening an incident. On the **3rd consecutive failure**, exactly **1** `Open` incident is created (enforced in both domain logic and PostgreSQL partial unique index `ux_incidents_monitor_open`). Additional failures increment `failure_count` without creating duplicates.
- **Automatic Recovery:** The first subsequent HTTP `2xx` check resets `consecutive_failures` to `0` and transitions the open incident to `Resolved` with `resolved_at` recorded atomically.
- **Notification Extensibility (`v2.0.0` Boundary):** `INotificationDispatcher` (`NotifyIncidentOpenedAsync`, `NotifyIncidentResolvedAsync`) is triggered with strict fault isolation after DB commit. `v2.0.0` uses `LoggingNotificationDispatcher` (no external SMTP/Webhook calls); `v2.1+` plugs in Email/Discord/Telegram/Webhook providers via DI.

### Configuring & Running `OpenPulse.Worker`
`OpenPulse.Worker` polls PostgreSQL on a `PeriodicTimer` tick, claims due active monitors via `FOR UPDATE SKIP LOCKED`, and executes bounded concurrent `GET`/`HEAD` probes protected by a custom `SocketsHttpHandler.ConnectCallback` (resolving DNS once, blocking loopback/private/link-local/cloud metadata IP ranges to mitigate DNS Rebinding, and enforcing `AllowAutoRedirect = false` + `HttpCompletionOption.ResponseHeadersRead`).

Configure via `.env` or environment variables:
- `Worker__PollingIntervalSeconds` (default: `10`)
- `Worker__MaxConcurrency` (default: `10`)
- `Worker__BatchSize` (default: `50`)
- `Monitoring__AllowPrivateNetworkTargets` (default: `false` — keep `false` unless intentionally monitoring trusted private LAN hosts)
- `Monitoring__MaxTransientNetworkRetries` (default: `1` — applies only to transient socket errors, never timeouts or HTTP `3xx`/`4xx`/`5xx`)

---

## Planned Technology Stack

| Layer | Technology | Purpose |
| :--- | :--- | :--- |
| **Backend Runtime & API** | `.NET 10 LTS`, ASP.NET Core Web API | REST API, authentication, validation, OpenAPI |
| **Background Execution** | .NET Generic Host (`BackgroundService`) | Dedicated monitoring worker for HTTP checks & incident evaluation |
| **ORM & Migrations** | Entity Framework Core (Npgsql provider) | Relational mapping, parameterized queries, schema migrations |
| **Validation** | FluentValidation | Strongly-typed request validation rules |
| **Database** | PostgreSQL | Primary relational store for users, monitors, check history, and incidents |
| **Frontend** | React, TypeScript, Vite, Tailwind CSS | Responsive SPA dashboard for monitor and incident management |
| **Containerization** | Docker & Docker Compose | Local development and single-command self-hosted deployment |
| **Automated Testing** | xUnit, Testcontainers for .NET | Unit tests, API & DB integration tests, worker tests, security tests |
| **CI/CD** | GitHub Actions | Automated build, lint, type-check, test, and security verification |

---

## v2.0.0 Core Capabilities (MVP)

- **User Accounts & Isolation:** Email/password registration, secure authentication, and strict single-user ownership isolation on every resource.
- **HTTP Endpoint Monitoring:** Support for `GET` and `HEAD` requests, configurable check intervals (minimum `60` seconds), and configurable timeouts (default `10` seconds, maximum `30` seconds).
- **Deterministic Health Evaluation:** HTTP `2xx` (`200`–`299`) is marked **Up**; all other status codes, timeouts, DNS failures, and network errors are marked **Down**.
- **Automated Incident Lifecycle:** Opens an incident after **3 consecutive failures** (strictly one open incident per monitor at a time) and auto-resolves on the first successful `2xx` check.
- **Monitor Control & History:** Pause/resume monitors, browse paginated check history, view latency measurements, and inspect incident timelines.
- **Dashboard Summary:** Aggregated view of monitor statuses, active incidents, 24-hour uptime percentage, and 24-hour average response time.
- **Notification Readiness:** Database schema (`notification_channels`) and domain abstraction boundary prepared for post-`v2.0.0` delivery plugins (Email, Discord, Telegram, Webhook).

---

## Documentation Index

### Core Architecture & Design Documents

| Document | Description |
| :--- | :--- |
| [00 — PRD & MVP Scope](./docs/00-prd-and-mvp-scope.md) | Product vision, target personas, user stories (`US-01`–`US-08`), v2.0.0 scope, functional requirements (`FR-01`–`FR-12`), acceptance criteria, and assumptions. |
| [01 — System Architecture](./docs/01-system-architecture.md) | Modular Monolith + separate Background Worker topology, project boundaries, Mermaid architecture & sequence diagrams, scheduling, concurrency, retry/timeout policy, incident state machine, and frontend architecture. |
| [02 — Database Design](./docs/02-database-design.md) | PostgreSQL relational schema (`users`, `monitors`, `monitor_checks`, `incidents`, `notification_channels`), constraints, indexing strategy, Mermaid ER diagram, retention policy, and partitioning roadmap. |
| [03 — API Specification](./docs/03-api-specification.md) | RESTful endpoint contracts for Auth, Monitors, Checks, Incidents, Dashboard Summary, pagination/filtering rules, and RFC 7807 `ProblemDetails` error format. |
| [04 — Security & Threat Model](./docs/04-security-threat-model.md) | Authentication vs. authorization, IDOR prevention, Defense-in-Depth SSRF mitigation (`SocketsHttpHandler.ConnectCallback`, DNS rebinding & redirect protection), rate limiting, CORS, secrets, and safe logging. |
| [05 — Testing Strategy](./docs/05-testing-strategy.md) | Testing pyramid across Unit, Integration (Testcontainers), Worker, and Security tests, plus an end-to-end `FR-01`–`FR-12` traceability matrix. |
| [06 — NFR, DevOps & Open Source](./docs/06-nfr-devops-and-opensource.md) | Measurable NFRs, Docker Compose topology, GitHub Actions CI design, open-source governance, and the complete Stage 0–10 delivery roadmap. |
| [07 — Stage 8 Security & Test Report](./docs/07-stage8-security-and-test-report.md) | AppSec audit results, `FR-01`–`FR-12` traceability matrix, security test coverage, and real locally measured concurrency & query latency benchmarks. |
| [08 — Self-Hosted Deployment Guide](./docs/08-self-hosted-deployment.md) | Production 4-container Docker Compose setup, secret generation, Nginx reverse proxy, HTTPS termination, structured logs, backups, and upgrades. |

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

## High-Level Roadmap to `v2.0.0`

| Stage | Milestone | Status |
| :--- | :--- | :--- |
| **Stage 0** | Product Scope, Assumptions & Constraints Alignment | Completed |
| **Stage 1** | Architecture, Database, API, Security, Testing & ADR Documentation | Completed |
| **Stage 2** | Solution Scaffolding, PostgreSQL Docker Compose, API/Worker/Frontend Foundation | Completed |
| **Stage 3** | Rich Domain Model, EF Core PostgreSQL Schema, Migrations & Testcontainers DB Tests | Completed |
| **Stage 4** | Auth (`/api/auth/*`), Monitor CRUD + Pause/Resume, FluentValidation, SSRF Guard & ProblemDetails | Completed |
| **Stage 5** | Background Monitoring Engine, Socket-Level SSRF `ConnectCallback`, Scheduler & Check History API | Completed |
| **Stage 6** | Incident Lifecycle Engine, Notification Foundation, Incidents & Dashboard Summary APIs | Completed |
| **Stage 7** | React + TypeScript + Tailwind Frontend Application (Auth, Dashboard, Monitors, Charts, Dark Mode & Vitest) | Completed |
| **Stage 8** | Security Hardening (SSRF, Rate Limiting, Security Headers, Fail-Fast Auth), Security & Performance Test Suites | Completed |
| **Stage 9** | Production Multi-Stage Dockerfiles, Self-Hosted Compose Stack, Structured JSON Logging & GitHub Actions CI | **Completed (Current)** |
| **Stage 10** | Open-Source Governance & `v2.0.0` Release | Planned |

For detailed Definition of Done (DoD) criteria for every stage, see [06 — NFR, DevOps & Open Source](./docs/06-nfr-devops-and-opensource.md#5-stage-010-delivery-roadmap).
