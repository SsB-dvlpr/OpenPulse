# 06 — Non-Functional Requirements, DevOps & Open Source Strategy

**Project:** OpenPulse V2  
**Target Release:** `v2.0.0`  
**Status:** Stage 1 — Architecture & Design  
**Related Documents:** [PRD & MVP Scope](./00-prd-and-mvp-scope.md) · [System Architecture](./01-system-architecture.md) · [Database Design](./02-database-design.md)

---

## 1. Measurable Non-Functional Requirements (NFRs)

All targets below are realistic, verifiable engineering goals for a single-node self-hosted Docker Compose deployment (e.g., 2 vCPU / 2 GB RAM VPS). They are **design targets to be measured during Stage 8–9**, not pre-implementation benchmark claims.

| Category | ID | Target / Criterion | Verification Method |
| :--- | :--- | :--- | :--- |
| **Performance** | `NFR-01` | Standard authenticated API read/write endpoints (`GET /api/monitors`, `POST /api/monitors`, `GET /api/monitors/{id}/checks`) target `< 200 ms` p95 response time under normal single-instance load (`<= 100` monitors, `30`-day check retention). | Integration profiling & PostgreSQL `EXPLAIN ANALYZE` on indexed queries. |
| **Performance** | `NFR-02` | Dashboard aggregation (`GET /api/dashboard/summary`) targets `< 300 ms` p95 by scoping aggregations strictly to the trailing 24-hour window using `ix_monitor_checks_monitor_id_checked_at`. | PostgreSQL `EXPLAIN ANALYZE` against seeded 30-day dataset. |
| **Scalability** | `NFR-03` | A single `OpenPulse.Worker` instance supports monitoring at least `100` active monitors at `60`-second intervals (`~1.67` checks/sec average) with bounded concurrency (`MaxConcurrentChecks = 20`) and zero overlapping checks per monitor. | Load simulation with local mock target server in Stage 8. |
| **Reliability** | `NFR-04` | An abrupt worker restart or crash must self-heal leased monitors automatically once `locked_until` (`timeout_seconds + 30s`) expires, with zero manual database intervention required. | Worker lease-expiry integration test. |
| **Reliability** | `NFR-05` | Check result recording, monitor status update, and incident transition execute within a single atomic database transaction so partial state cannot be persisted on crash. | Integration test verifying transaction rollback on failure. |
| **Security** | `NFR-06` | `100%` of automated security tests (unauthenticated `401`, IDOR `404`, SSRF blocklist/redirect suite, rate-limiting `429`) must pass on every CI run. Zero high/critical known vulnerabilities in direct dependencies at release. | GitHub Actions security test suite + `dotnet list package --vulnerable` + `npm audit`. |
| **Observability** | `NFR-07` | Both `OpenPulse.Api` and `OpenPulse.Worker` emit structured JSON logs (with `TraceId`, `MonitorId`, `UserId`, `ElapsedMs`), expose Docker-compatible health probes (`/health/live`, `/health/ready`), and return RFC 7807 `ProblemDetails` with `traceId` on errors. | Container healthcheck verification & log schema inspection. |
| **Maintainability** | `NFR-08` | Strict inward layer dependency rules (`Domain` has zero external package dependencies); all major architectural decisions are documented in `docs/adr/`. Zero compiler warnings treated as errors (`TreatWarningsAsErrors` optional in CI). | Solution dependency inspection & CI build checks. |
| **Testability** | `NFR-09` | Core business rules in `OpenPulse.Domain` and `OpenPulse.Application` achieve `>= 80%` branch/line test coverage; all 12 functional requirements (`FR-01`–`FR-12`) map to automated tests. | CI coverage report (`coverlet` / `dotnet test --collect:"XPlat Code Coverage"`). |
| **Portability** | `NFR-10` | Full stack boots cleanly on Linux, macOS, and Windows (Docker Desktop) via a single `docker compose up --build` command after copying `.env.example` to `.env`. | Fresh-environment smoke test before `v2.0.0` tag. |

---

## 2. Docker Compose Service Topology

Self-hosted deployment uses a clean 4-container Docker Compose topology on an isolated internal Docker bridge network:

```mermaid
flowchart TB
    HostPort["Host Port (e.g. :8080)"] --> Frontend

    subgraph InternalNet["Docker Bridge Network: openpulse-net"]
        Frontend["openpulse-frontend\nNginx serving Vite build\nReverse proxy /api -> openpulse-api"]
        Api["openpulse-api\n.NET 10 ASP.NET Core\nPort 5000 (internal)"]
        Worker["openpulse-worker\n.NET 10 Generic Host\nNo inbound ports"]
        Postgres[("openpulse-postgres\nPostgreSQL 16 Alpine\nNamed Volume: pgdata")]
    end

    Frontend --> Api
    Api --> Postgres
    Worker --> Postgres
```

### Container Design Principles
- **Least Privilege:** Both `openpulse-api` and `openpulse-worker` run as non-root users (`app` user in official `.NET 10` Alpine/Chiseled runtime images).
- **Minimal Exposure:** Only `openpulse-frontend` publishes a host port by default; `openpulse-postgres` and `openpulse-api` stay on the internal Docker network (with optional dev compose override for direct Swagger/DB access during development).
- **Deterministic Startup Order:** `openpulse-api` and `openpulse-worker` declare `depends_on: postgres: condition: service_healthy` using `pg_isready`.
- **Database Migrations:** Applied cleanly via a dedicated migration step or controlled startup guard on `openpulse-api` (single leader responsibility so `openpulse-worker` never races migrations).
- **Configuration via `.env`:** All secrets (`POSTGRES_PASSWORD`, `JWT_SIGNING_KEY`), retention settings (`CHECK_RETENTION_DAYS`), and worker limits (`MAX_CONCURRENT_CHECKS`) are injected via environment variables.

---

## 3. GitHub Actions CI Pipeline Design

Planned CI workflow (`.github/workflows/ci.yml`) triggered on every `push` to `main` and every `pull_request`:

| Job | Trigger / Runner | Steps |
| :--- | :--- | :--- |
| **`backend-build-and-unit-tests`** | `ubuntu-latest` | Checkout -> Setup `.NET 10` -> `dotnet restore` -> `dotnet build --no-restore --configuration Release` -> `dotnet test tests/OpenPulse.UnitTests` -> Check vulnerable packages (`dotnet list package --vulnerable`). |
| **`backend-integration-and-security-tests`** | `ubuntu-latest` (Docker pre-installed for Testcontainers) | Checkout -> Setup `.NET 10` -> `dotnet test tests/OpenPulse.IntegrationTests` (runs API, PostgreSQL migration, Worker, and Security/SSRF suites against ephemeral Testcontainers PostgreSQL). |
| **`frontend-verify`** | `ubuntu-latest` | Checkout -> Setup Node.js LTS -> `npm ci` -> `npm run lint` (ESLint) -> `npm run typecheck` (`tsc --noEmit`) -> `npm run build` (`vite build`) -> `npm audit --audit-level=high`. |
| **`docker-compose-validate`** | `ubuntu-latest` | Validate `docker compose config` and build container images (`docker build`) to ensure Dockerfiles never drift or break. |

---

## 4. Open Source Strategy

### 4.1 License Selection (Pending Owner Confirmation)
Before tagging `v2.0.0`, the repository owner will choose between two OSI-approved permissive licenses. **No `LICENSE` file is finalized until the project owner confirms their preference.**

| Aspect | MIT License | Apache License 2.0 |
| :--- | :--- | :--- |
| **Simplicity & Readability** | Very short, widely understood by students and indie developers. | Longer legal text, enterprise-standard. |
| **Patent Protection** | No explicit patent grant clause. | Includes an explicit patent license grant and retaliation clause. |
| **Modification Notice** | Only requires preserving copyright & license notice. | Requires documenting significant changes made to files and preserving `NOTICE` file. |
| **Best Fit For** | Maximum adoption, minimal friction for small/solo projects. | Projects expecting corporate contributors or desiring explicit patent protection. |

### 4.2 Planned Community & Governance Files (Stage 10)
- `LICENSE` — Chosen open-source license (MIT or Apache 2.0).
- `CONTRIBUTING.md` — Local setup instructions, coding conventions, ADR guidelines, and PR checklist.
- `CODE_OF_CONDUCT.md` — Contributor Covenant welcoming respectful collaboration.
- `SECURITY.md` — Responsible vulnerability disclosure policy (especially critical for SSRF and authentication reports).
- `CHANGELOG.md` — Keep a Changelog format starting from `v2.0.0`.
- `.github/ISSUE_TEMPLATE/` & `.github/PULL_REQUEST_TEMPLATE.md` — Structured bug report, feature request, and PR review templates.

### 4.3 Versioning, Commits & Workflow
- **Versioning:** Strict **Semantic Versioning (`SemVer 2.0.0`)** starting with `v2.0.0` for the first stable release (`v2.0.x` for patches, `v2.1.0` for backward-compatible features such as notification channels).
- **Commit Messages:** **Conventional Commits** (`feat:`, `fix:`, `docs:`, `refactor:`, `test:`, `chore:`, `ci:`, `security:`) with optional scopes (e.g., `feat(worker): add bounded concurrency semaphore`).
- **Branching Model:** Trunk-based development with short-lived feature branches (`feat/<topic>`, `fix/<topic>`, `docs/<topic>`) merged into `main` via Pull Requests after all CI checks pass.

---

## 5. Stage 0–10 Delivery Roadmap

| Stage | Scope | Definition of Done (DoD) |
| :--- | :--- | :--- |
| **Stage 0** | Product Scope & Core Constraints | MVP scope, exclusions, HTTP `2xx` rule, `GET`/`HEAD` limit, `60s`/`10s`/`30s` timing bounds, and 3-failure incident rule approved. |
| **Stage 1** | Architecture, Design, Testing & Docs *(Current)* | `README.md`, `docs/00`–`06`, and `ADR-001`–`006` complete, internally consistent, zero broken links, valid Mermaid diagrams, pushed to `main`. |
| **Stage 2** | Solution Scaffolding, Domain, EF Core & Docker Compose | `.NET 10` solution & 7 projects created, domain entities & enums implemented, EF Core configurations & initial PostgreSQL migration verified, base Docker Compose runs PostgreSQL + skeleton API/Worker. |
| **Stage 3** | Authentication, Authorization & User Isolation | Register, login, refresh rotation, logout, `/api/auth/me` working; PBKDF2 hashing, JWT + HttpOnly cookies, rate limiting, and `ICurrentUserService` verified by integration tests. |
| **Stage 4** | Monitor CRUD, Pause/Resume & SSRF Pre-Validation | All `/api/monitors` endpoints implemented with FluentValidation, pagination/filtering, ownership isolation (`404` on cross-user access), and API-layer SSRF URL pre-validation. |
| **Stage 5** | Background Worker, Socket-Level SSRF & Incident Engine | `MonitorSchedulerService` with `FOR UPDATE SKIP LOCKED` leasing, `SemaphoreSlim` concurrency, `SocketsHttpHandler.ConnectCallback` SSRF guard, `AllowAutoRedirect = false`, 3-failure incident state machine, `NoOpNotificationDispatcher`, and retention cleanup job verified. |
| **Stage 6** | Check History, Incidents & Dashboard Summary APIs | `/api/monitors/{id}/checks`, `/api/incidents`, `/api/monitors/{id}/incidents`, and `/api/dashboard/summary` implemented and optimized with verified PostgreSQL index usage. |
| **Stage 7** | React + TypeScript + Tailwind Frontend | All 9 pages implemented (Login, Register, Dashboard, Monitor List, Create/Edit Monitor, Monitor Details, Settings, Profile), TanStack Query hooks, in-memory JWT + cookie refresh flow, responsive layout, zero TypeScript/ESLint errors. |
| **Stage 8** | Comprehensive Testing & Security Audit | Full Unit, Integration (Testcontainers), Worker, and Security/SSRF suites green; `FR-01`–`FR-12` traceability 100% covered; domain/application coverage `>= 80%`. |
| **Stage 9** | Observability, Hardening, CI/CD & Docs Polish | Structured logging, `/health/live` & `/health/ready`, GitHub Actions CI pipeline green across all jobs, `docker compose up --build` smoke-tested from scratch, OpenAPI docs updated. |
| **Stage 10** | Open-Source Governance & `v2.0.0` Release | Final `LICENSE` added, `CONTRIBUTING.md`, `CODE_OF_CONDUCT.md`, `SECURITY.md`, `CHANGELOG.md`, GitHub templates committed, release notes published, and git tag `v2.0.0` created. |
