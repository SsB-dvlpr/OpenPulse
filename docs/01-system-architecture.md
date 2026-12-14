# 01 — System Architecture

**Project:** OpenPulse V2  
**Target Release:** `v2.0.0`  
**Status:** Stage 1 — Architecture & Design  
**Related ADRs:** [ADR-001](./adr/ADR-001-modular-monolith-with-separate-worker.md) · [ADR-002](./adr/ADR-002-postgresql-and-ef-core.md) · [ADR-004](./adr/ADR-004-ssrf-defense-in-depth.md) · [ADR-006](./adr/ADR-006-react-typescript-tailwind-frontend.md)

---

## 1. Architectural Style: Modular Monolith + Separate Background Worker

OpenPulse V2 uses a **Modular Monolith** backend architecture paired with a **separate Background Worker process**, backed by a single **PostgreSQL** database and served alongside a **React + TypeScript** Single-Page Application (SPA).

### Why This Topology?
- **Clean Process Separation:** The HTTP API (`OpenPulse.Api`) handles user-facing requests with low latency, while the monitoring engine (`OpenPulse.Worker`) executes outbound network I/O, timeouts, and incident evaluations independently. A surge of slow external targets in the worker cannot starve API request threads.
- **Shared Domain Core Without Microservice Overhead:** Both `OpenPulse.Api` and `OpenPulse.Worker` reference the same `OpenPulse.Application`, `OpenPulse.Domain`, and `OpenPulse.Infrastructure` libraries. There is no message broker, distributed transaction manager, or service mesh to maintain for a self-hosted `v2.0.0` deployment.
- **Clear Scaling Path:** Because the worker coordinates due monitors through PostgreSQL row leasing (`locked_until` + `FOR UPDATE SKIP LOCKED`), multiple worker replicas can be run in the future without redesigning the core domain.

---

## 2. Solution & Project Structure

Planned `.NET 10 LTS` solution layout (to be scaffolded in Stage 2):

```text
OpenPulse/
├── src/
│   ├── OpenPulse.Domain/            # Pure domain entities, enums, domain rules, exceptions
│   ├── OpenPulse.Application/       # Use cases, DTOs, FluentValidation validators, abstractions
│   ├── OpenPulse.Infrastructure/    # EF Core DbContext, migrations, HTTP/SSRF client, auth services
│   ├── OpenPulse.Api/               # ASP.NET Core Web API host, endpoints, middleware, DI composition
│   └── OpenPulse.Worker/            # .NET Generic Host background worker (scheduler + cleanup jobs)
├── tests/
│   ├── OpenPulse.UnitTests/         # Fast isolated domain, validator, and SSRF IP-check unit tests
│   └── OpenPulse.IntegrationTests/  # WebApplicationFactory + Testcontainers PostgreSQL + Worker + Security tests
├── frontend/                        # React + TypeScript + Vite + Tailwind CSS SPA
└── docs/                            # Architecture, design specs, and ADRs
```

### Project Responsibilities & Explicit Non-Responsibilities

| Project | Responsibilities (What It DOES) | Explicit Non-Responsibilities (What It Does NOT Do) |
| :--- | :--- | :--- |
| **`OpenPulse.Domain`** | Defines core entities (`User`, `Monitor`, `MonitorCheck`, `Incident`, `NotificationChannel`), enums (`MonitorStatus`, `IncidentStatus`, `HttpMethodType`, `NotificationChannelType`), domain constants (`MinIntervalSeconds = 60`, `IncidentFailureThreshold = 3`), and pure state-transition methods (e.g., `RecordCheckResult`, `Pause`, `Resume`). | **Does NOT** reference EF Core, ASP.NET Core, `HttpClient`, FluentValidation, or any NuGet infrastructure library. Contains zero I/O, SQL, or serialization attributes. |
| **`OpenPulse.Application`** | Orchestrates use cases (services/handlers for Auth, Monitors, Checks, Incidents, Dashboard, Check Execution), defines Request/Response DTOs, implements FluentValidation validators, defines clean port interfaces (`IApplicationDbContext`, `IMonitorHttpChecker`, `ISsrfUrlValidator`, `IPasswordHasher`, `ITokenService`, `INotificationDispatcher`, `IDateTimeProvider`). | **Does NOT** know about HTTP controllers, status codes, cookies, PostgreSQL SQL dialects, `SocketsHttpHandler`, or raw JWT signing keys. Does **not** introduce unnecessary generic `IRepository<T>` wrappers over `DbSet<T>`. |
| **`OpenPulse.Infrastructure`** | Implements `OpenPulseDbContext` (EF Core + Npgsql), entity type configurations, database migrations, `SocketsHttpHandler`-based SSRF-protected HTTP probe client, `PasswordHasher` wrapper, JWT/refresh token generator, and `NoOpNotificationDispatcher`. | **Does NOT** contain business rules (such as incident failure thresholds), ASP.NET Core route mapping, or background scheduling loops. |
| **`OpenPulse.Api`** | Hosts the ASP.NET Core Web API, configures DI, authentication/authorization middleware, rate limiting, CORS, global RFC 7807 `ProblemDetails` exception handling, health checks (`/health/live`, `/health/ready`), OpenAPI/Swagger, and thin controllers/minimal endpoints delegating directly to `OpenPulse.Application`. | **Does NOT** execute scheduled monitoring checks, write raw EF Core queries directly in controllers, or hold business invariants. |
| **`OpenPulse.Worker`** | Runs `BackgroundService` loops: (1) `MonitorSchedulerService` that claims due monitors and executes bounded concurrent checks via `OpenPulse.Application`, and (2) `CheckRetentionCleanupService` that periodically deletes expired `monitor_checks` rows. | **Does NOT** expose public REST endpoints, authenticate end-users, or bypass `OpenPulse.Application` domain logic when recording checks/incidents. |
| **`OpenPulse.UnitTests`** | Tests pure domain transitions, incident threshold rules, uptime/latency math, FluentValidation rules, and SSRF IP range classification without any external infrastructure. | **Does NOT** connect to PostgreSQL, Docker, or the real network. |
| **`OpenPulse.IntegrationTests`** | Boots `OpenPulse.Api` via `WebApplicationFactory` against a real PostgreSQL container (Testcontainers), verifies migrations, auth/IDOR isolation, worker execution with mocked `HttpMessageHandler`, and SSRF payloads. | **Does NOT** make outbound requests to third-party public websites on the internet. |

---

## 3. Layer Dependency Rules

Dependencies point strictly **inward** toward `OpenPulse.Domain`:

```text
OpenPulse.Api ──────────┐
                        ├──► OpenPulse.Application ──► OpenPulse.Domain
OpenPulse.Worker ───────┤            ▲
                        │            │
                        └──► OpenPulse.Infrastructure ─┘
```

### Avoiding Over-Abstraction
- **No Generic Repository / Unit-of-Work Wrapper:** EF Core's `DbContext` already implements the Unit of Work and Repository (`DbSet<T>`) patterns. `OpenPulse.Application` depends on a focused `IApplicationDbContext` interface exposing `DbSet<T>` properties and `SaveChangesAsync`, plus specialized query/claiming ports where PostgreSQL-specific SQL is needed (such as `IMonitorLeaseStore` for `FOR UPDATE SKIP LOCKED`).
- **No MediatR Unless Justified:** Use explicit, strongly-typed application services (e.g., `MonitorService`, `AuthService`, `DashboardService`, `MonitorCheckExecutor`) rather than an extra mediator indirection layer. This keeps stack traces, navigation, and onboarding simple for contributors.

---

## 4. System Architecture Diagram

```mermaid
flowchart TB
    User["User Browser"]

    subgraph DockerHost["Self-Hosted Docker Compose Environment"]
        Frontend["Frontend Container\nReact + TypeScript + Tailwind\n(Nginx Static + /api Reverse Proxy)"]
        Api["OpenPulse.Api\n.NET 10 ASP.NET Core Web API\nAuth · Monitors · Checks · Incidents · Dashboard"]
        Worker["OpenPulse.Worker\n.NET 10 BackgroundService\nScheduler · Bounded Check Runner · Retention Cleanup"]
        Db[("PostgreSQL\nusers · monitors · monitor_checks\nincidents · notification_channels")]
    end

    ExternalTargets["External HTTP/HTTPS Target APIs\n(Public Internet)"]

    User -->|"HTTPS / HTTP"| Frontend
    Frontend -->|"/api/* Proxy"| Api
    Api -->|"EF Core (Npgsql) scoped by user_id"| Db
    Worker -->|"Lease Due Monitors & Save Results"| Db
    Worker -->|"GET / HEAD Probes (SSRF Guard)"| ExternalTargets
```

---

## 5. End-to-End Sequence Diagram

The following sequence traces the full lifecycle from monitor creation to background check execution, incident state transition, and dashboard consumption:

```mermaid
sequenceDiagram
    autonumber
    actor User as Authenticated User
    participant UI as React Frontend
    participant API as OpenPulse.Api
    participant DB as PostgreSQL
    participant Worker as OpenPulse.Worker
    participant Target as Target HTTP API

    User->>UI: Create Monitor (GET, 60s interval, 10s timeout)
    UI->>API: POST /api/monitors (Bearer JWT)
    API->>API: FluentValidation + SSRF URL Pre-Check
    API->>DB: INSERT INTO monitors (status='Pending', next_check_at=NOW())
    DB-->>API: Monitor Created (UUID)
    API-->>UI: 201 Created (MonitorResponse)

    loop Every 5s Polling Tick
        Worker->>DB: Claim due monitors (FOR UPDATE SKIP LOCKED, set locked_until)
        DB-->>Worker: Batch of due monitors
        Worker->>Worker: Acquire SemaphoreSlim slot (max bounded concurrency)
        Worker->>Worker: Resolve DNS & verify IP via SSRF ConnectCallback
        Worker->>Target: HTTP GET/HEAD (CancellationToken = timeout_seconds)
        alt HTTP 2xx Response
            Target-->>Worker: 200 OK (latency measured via Stopwatch)
            Worker->>DB: INSERT monitor_checks (is_up=true, status_code=200)
            Worker->>DB: UPDATE monitors (status='Up', consecutive_failures=0, next_check_at=NOW()+interval, locked_until=NULL)
            opt Open Incident Exists
                Worker->>DB: UPDATE incidents SET status='Resolved', resolved_at=NOW()
            end
        else Non-2xx, Timeout, or Network Error
            Target-->>Worker: 503 Service Unavailable / Timeout
            Worker->>DB: INSERT monitor_checks (is_up=false, error_message)
            Worker->>DB: UPDATE monitors (status='Down', consecutive_failures+=1, next_check_at=NOW()+interval, locked_until=NULL)
            opt consecutive_failures == 3 AND No Open Incident
                Worker->>DB: INSERT incidents (status='Open', started_at=checked_at, failure_count=3)
            end
            opt Open Incident Already Exists
                Worker->>DB: UPDATE incidents SET failure_count = failure_count + 1
            end
        end
    end

    User->>UI: Open Dashboard
    UI->>API: GET /api/dashboard/summary (Bearer JWT)
    API->>DB: Query user's monitors, 24h checks, and open incidents
    DB-->>API: Aggregated metrics
    API-->>UI: 200 OK (DashboardSummaryResponse)
```

---

## 6. Deep-Dive Backend Engine Design

### 6.1 Monitoring Interval Management & Worker Scheduling

The worker runs a lightweight polling loop (`MonitorSchedulerService`) powered by `PeriodicTimer` (default tick interval: **5 seconds**, configurable via environment variable).

1. **Due-Monitor Claiming Query (Atomic Lease):**
   To prevent two ticks (or future multiple worker instances) from picking up the same monitor simultaneously, the worker executes a single transactional PostgreSQL claim query:

   ```sql
   WITH due_monitors AS (
       SELECT id
       FROM monitors
       WHERE is_active = TRUE
         AND next_check_at <= NOW()
         AND (locked_until IS NULL OR locked_until <= NOW())
       ORDER BY next_check_at ASC
       LIMIT @batchSize
       FOR UPDATE SKIP LOCKED
   )
   UPDATE monitors m
   SET locked_until = NOW() + make_interval(secs => m.timeout_seconds + 30)
   FROM due_monitors d
   WHERE m.id = d.id
   RETURNING m.*;
   ```

2. **Why Lease Duration = `timeout_seconds + 30s`?**
   - Maximum check timeout is `30s`, so a normal check always finishes well before the lease expires.
   - If the worker container crashes abruptly mid-check, `locked_until` automatically expires after at most `60s`, allowing the monitor to self-heal on the next tick without manual intervention.

3. **Drift-Resistant Next-Check Calculation:**
   Upon completing a check at `checkedAt`, `next_check_at` is set to `checkedAt + TimeSpan.FromSeconds(interval_seconds)` and `locked_until` is cleared (`NULL`). This guarantees a monitor never schedules back-to-back catch-up bursts after a worker restart.

### 6.2 Concurrency Control

- **Bounded Parallelism:** The worker uses a configurable `SemaphoreSlim` (default `MaxConcurrentChecks = 20`, configurable via `Worker:MaxConcurrentChecks`). Each claimed batch is dispatched via `Task.WhenAll` gated by the semaphore so outbound sockets, DNS lookups, and database connections stay bounded.
- **No Overlapping Checks per Monitor:** Guaranteed at the database level by `locked_until` + `FOR UPDATE SKIP LOCKED`, ensuring a monitor with a 60s interval and a slow 30s timeout can never execute two concurrent probes against itself.
- **Scoped `DbContext` per Check:** Each check execution resolves its own DI `IServiceScope` (and therefore its own `OpenPulseDbContext`), preventing EF Core thread-safety violations under parallel execution.
- **Graceful Shutdown:** When `StoppingToken` is triggered (e.g., `SIGTERM` during container deploy), the scheduler stops claiming new batches and waits (up to `HostOptions.ShutdownTimeout`) for in-flight checks to persist results and release leases cleanly.

### 6.3 Timeout Enforcement & Controlled Retry Policy

- **Strict Timeout Enforcement:** Every outbound HTTP probe uses a linked `CancellationTokenSource` combining the worker's `stoppingToken` and a per-monitor timeout (`TimeSpan.FromSeconds(monitor.TimeoutSeconds)` — default `10s`, max `30s`). The `HttpClient.Timeout` is set to `Timeout.InfiniteTimeSpan` so per-request cancellation tokens control exact deadlines.
- **Response Body Protection:** The probe calls `HttpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)` so OpenPulse V2 evaluates the HTTP status code immediately after headers arrive without downloading gigabytes of response body. Response streams are disposed immediately.
- **Controlled Retry Policy (Avoiding Retry Storms):**
  - OpenPulse V2 intentionally executes **0 automatic retries within a single scheduled check execution** (or at most 0 retries by default).
  - **Rationale:** Because the incident state machine already requires **3 consecutive failed checks** before declaring an incident, transient single-check blips are naturally filtered out across intervals without multiplying load against an already-struggling target server. Retrying immediately inside a check would distort `response_time_ms` accuracy, stretch lease times beyond `timeout_seconds`, and risk causing retry storms against degraded APIs.

### 6.4 Incident State Machine

```mermaid
stateDiagram-v2
    [*] --> Pending : Monitor Created

    Pending --> Up : Check 2xx (consecutive_failures = 0)
    Pending --> Down_NoIncident : Check Failed (consecutive_failures = 1)

    Up --> Up : Check 2xx (consecutive_failures = 0)
    Up --> Down_NoIncident : Check Failed (consecutive_failures = 1)

    Down_NoIncident --> Up : Check 2xx (consecutive_failures = 0)
    Down_NoIncident --> Down_NoIncident : Check Failed (consecutive_failures = 2)
    Down_NoIncident --> Down_OpenIncident : 3rd Consecutive Failure (Open Incident, failure_count = 3)

    Down_OpenIncident --> Down_OpenIncident : Check Failed (increment consecutive_failures & failure_count)
    Down_OpenIncident --> Up : Check 2xx (Resolve Incident, consecutive_failures = 0)

    Pending --> Paused : User Pauses
    Up --> Paused : User Pauses
    Down_NoIncident --> Paused : User Pauses
    Down_OpenIncident --> Paused : User Pauses (Open incident preserved)

    Paused --> Pending : User Resumes (next_check_at = NOW)
```

**Transactional Atomicity:** Inserting the `monitor_checks` row, updating `monitors` (`status`, `consecutive_failures`, `last_checked_at`, `next_check_at`, `locked_until`), and creating/updating/resolving the `incidents` row are committed in a **single PostgreSQL transaction** per check result.

**Edge Case — Pause During an Open Incident:** If a user pauses a monitor while an incident is `Open`, the worker stops checking it and preserves the incident history. When resumed, the next successful `2xx` check will resolve the open incident cleanly.

---

## 7. Frontend Architecture Outline

The frontend is a standalone **React + TypeScript + Vite + Tailwind CSS** application (see [ADR-006](./adr/ADR-006-react-typescript-tailwind-frontend.md)).

### Planned Directory Layout (`frontend/src/`)
```text
frontend/src/
├── api/             # Typed fetch/Axios HTTP client with JWT attachment & 401 refresh interceptor
├── components/      # Reusable UI primitives (StatusBadge, Pagination, Modal, LatencyChart)
├── context/         # AuthContext (in-memory access token + /api/auth/me bootstrap)
├── hooks/           # TanStack Query hooks (useMonitors, useMonitorChecks, useIncidents, useDashboard)
├── layouts/         # AuthLayout (public), AppShellLayout (sidebar + top bar)
├── pages/           # Route-level page components
├── types/           # TypeScript interfaces mirroring backend API contracts
└── utils/           # UTC-to-local date formatting, duration & uptime formatters
```

### Routing & Page Map

| Route | Page | Access | Primary API Endpoints Used |
| :--- | :--- | :--- | :--- |
| `/login` | **Login** | Public (redirect if authenticated) | `POST /api/auth/login` |
| `/register` | **Register** | Public (redirect if authenticated) | `POST /api/auth/register` |
| `/` | **Dashboard** | Protected | `GET /api/dashboard/summary` |
| `/monitors` | **Monitor List** | Protected | `GET /api/monitors`, `POST /api/monitors/{id}/pause`, `POST /api/monitors/{id}/resume`, `DELETE /api/monitors/{id}` |
| `/monitors/new` | **Create Monitor** | Protected | `POST /api/monitors` |
| `/monitors/:id/edit` | **Edit Monitor** | Protected | `GET /api/monitors/{id}`, `PUT /api/monitors/{id}` |
| `/monitors/:id` | **Monitor Details** | Protected | `GET /api/monitors/{id}`, `GET /api/monitors/{id}/checks`, `GET /api/monitors/{id}/incidents` |
| `/settings` | **Settings** | Protected | Displays notification channel readiness notice (`v2.0.0` foundation) & application preferences |
| `/profile` | **Profile** | Protected | `GET /api/auth/me`, `POST /api/auth/logout` |

### State Management Strategy (No Redux)
- **Server State:** Managed by **TanStack Query (React Query)** for caching, background refetching (e.g., 30-second auto-refresh on Dashboard and Monitor Details), loading/error states, and cache invalidation after mutations.
- **Auth State:** Lightweight React `AuthContext` storing the short-lived JWT access token **in memory** (not `localStorage`, minimizing XSS token theft risk) and restoring sessions on page reload via the HttpOnly refresh token cookie (`POST /api/auth/refresh`).
- **Form State:** **React Hook Form** + **Zod** mirroring backend FluentValidation rules for instant client-side feedback.
- **Why No Redux?** Over 95% of OpenPulse V2's client state is remote server data. TanStack Query + React Context eliminates boilerplate while providing superior caching and synchronization semantics.
