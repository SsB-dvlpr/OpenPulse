# 00 — Product Requirements Document (PRD) & MVP Scope

**Project:** OpenPulse V2  
**Target Release:** `v2.0.0`  
**Status:** Stage 1 — Architecture & Design  
**Related Documents:** [System Architecture](./01-system-architecture.md) · [Database Design](./02-database-design.md) · [API Specification](./03-api-specification.md) · [Testing Strategy](./05-testing-strategy.md)

---

## 1. Product Vision

OpenPulse V2 is an open-source, self-hosted API monitoring platform built from scratch for developers who want transparent, reliable, and secure uptime monitoring under their own infrastructure control.

Many hosted uptime tools introduce recurring subscription fees, opaque data retention policies, or strict check-frequency limits, while overly complex enterprise observability suites require heavy operational overhead. OpenPulse V2 bridges that gap by delivering a focused, self-hostable monitoring platform with:

1. **Deterministic HTTP health checks** executed asynchronously by a dedicated background worker.
2. **Noise-resistant incident detection** that prevents alert fatigue from transient single-packet blips by requiring consecutive failures before opening an incident.
3. **Security-first self-hosting**, protecting the host's internal network from Server-Side Request Forgery (SSRF) when probing user-configured URLs.
4. **Clean extensibility**, laying a maintainable architectural foundation for future notification channels, richer check types, and multi-user collaboration after `v2.0.0`.

OpenPulse V2 is a fresh start (`v2.0.0`). There is no prior codebase, no legacy schema, and no backward-compatibility constraint.

---

## 2. Target Users

| Persona | Profile | Primary Goals |
| :--- | :--- | :--- |
| **Solo Developer / Indie Hacker** | Runs side projects, personal APIs, and small SaaS backends on a VPS or home server. | Monitor HTTP endpoints without paying per-monitor SaaS fees; verify uptime and latency from a clean dashboard. |
| **Computer Science / Engineering Student** | Builds portfolio projects and learns production-grade backend engineering. | Self-host a real monitoring tool via Docker Compose; study and contribute to a clean `.NET 10` + PostgreSQL + React codebase. |
| **Small DevOps / Self-Hosting Enthusiast** | Operates private or public web services on Docker hosts. | Track endpoint availability, inspect outage timelines, and retain full ownership of check history data. |

---

## 3. User Stories

### `US-01` — User Registration & Authentication
> As a **developer**, I want to register an account with my email and password and sign in securely, so that my monitors and check history are private and protected.

### `US-02` — Create & Configure an HTTP Monitor
> As an **authenticated user**, I want to register an HTTP/HTTPS endpoint with a name, URL, HTTP method (`GET` or `HEAD`), check interval, and timeout, so that OpenPulse V2 continuously checks its availability.

### `US-03` — Manage Monitor Lifecycle (Edit, Pause, Resume, Delete)
> As an **authenticated user**, I want to update monitor settings, temporarily pause checks during maintenance, resume monitoring afterward, or delete obsolete monitors, so that my monitoring configuration stays accurate.

### `US-04` — Automated Background Health Checks
> As a **platform user**, I want the system to automatically execute scheduled HTTP checks in the background at each monitor's configured interval, so that endpoint status stays current without manual intervention.

### `US-05` — Reliable Incident Detection & Auto-Resolution
> As a **service owner**, I want an incident to be opened only after 3 consecutive failed checks and automatically resolved on the first subsequent successful check, so that brief transient blips do not create false outages while real outages are accurately tracked.

### `US-06` — Inspect Check History & Latency
> As a **developer**, I want to inspect a paginated history of past checks (timestamp, Up/Down state, HTTP status code, response time in milliseconds, and failure reason) for any of my monitors, so that I can diagnose downtime and latency spikes.

### `US-07` — Dashboard Health Overview
> As an **authenticated user**, I want a dashboard summary showing total monitors, Up/Down/Paused/Pending counts, active open incidents, 24-hour uptime percentage, and 24-hour average response time, so that I can assess system health at a glance.

### `US-08` — Profile & Account Settings Readiness
> As an **authenticated user**, I want to view my account profile and access a settings area prepared for future notification channel integrations, so that I can manage my session cleanly today and adopt alerts in future releases.

---

## 4. v2.0.0 MVP Scope

### In Scope (`v2.0.0`)

- **Authentication & User Isolation**
  - Email/password registration, login, token refresh, logout, and current-user profile (`GET /api/auth/me`).
  - Strict single-user ownership: every monitor, check history entry, incident, and dashboard metric is scoped exclusively to the authenticated user.
- **Monitor Management**
  - Full CRUD (`Create`, `Read`, `Update`, `Delete`) for HTTP/HTTPS monitors.
  - Supported HTTP methods: `GET` and `HEAD` only.
  - Configurable check interval: minimum `60` seconds (maximum `86400` seconds).
  - Configurable request timeout: default `10` seconds, minimum `1` second, maximum `30` seconds.
  - Pause and resume controls (`is_active` toggle with status transitions).
- **Automated Background Monitoring**
  - Dedicated background worker polling due monitors, executing bounded concurrent HTTP checks, preventing overlapping checks on the same monitor, and persisting every check result.
  - Defense-in-depth SSRF protection on both API submission and Worker socket execution.
- **Incident Engine**
  - Opens an incident on **3 consecutive failures**.
  - Enforces a maximum of **1 open incident per monitor** at any time.
  - Automatically resolves the open incident on the first subsequent HTTP `2xx` check.
- **Observability & Dashboard**
  - Paginated check history per monitor with time-range and status filtering.
  - Paginated incident lists (global per user and scoped per monitor).
  - Dashboard summary aggregating monitor states, active incidents, 24-hour uptime percentage, and 24-hour average response time.
- **Notification Foundation (Schema & Interface Only)**
  - Database schema (`notification_channels` table) and application-layer abstraction (`INotificationDispatcher` with a no-op implementation) ready for post-`v2.0.0` alert delivery.
- **Web Dashboard & Self-Hosting**
  - Responsive React + TypeScript + Tailwind CSS frontend covering Login, Register, Dashboard, Monitor List, Create/Edit Monitor, Monitor Details, Settings, and Profile.
  - Docker Compose configuration for PostgreSQL, API, Worker, and Frontend.

### Explicitly Out of Scope for `v2.0.0`

| Feature | Reason for Deferral | Planned Horizon |
| :--- | :--- | :--- |
| **3rd-Party Notification Delivery** (Email, Discord, Telegram, Webhook) | Requires SMTP/webhook queue, retry dead-letter handling, and secret encryption; schema and interface boundary are prepared in `v2.0.0`. | `v2.1.0` |
| **Teams, Organizations & RBAC** | Adds complex invitation, role matrix, and multi-tenant authorization overhead before single-user core is hardened. | `v2.2.0+` |
| **Public Status Pages** | Introduces public unauthenticated read surfaces, custom domains, and caching concerns. | `v2.2.0+` |
| **Non-HTTP Check Types** (TCP, ICMP Ping, DNS, SSL Expiry) | Different network permissions (e.g., raw sockets for ICMP) and protocol runners. | `v2.1.0+` |
| **Custom Response Body / JSON Assertions** | Increases memory footprint and parsing complexity; `v2.0.0` validates HTTP `2xx` status only. | `v2.1.0+` |
| **Multi-Region Distributed Probes** | Requires distributed coordination, consensus quorum, and regional agent authentication. | `v3.0.0` |
| **Billing / Subscription Management** | OpenPulse V2 is an open-source, self-hosted platform. | Not planned |

---

## 5. Functional Requirements (`FR-01` – `FR-12`)

| ID | Requirement | Priority | Linked User Story |
| :--- | :--- | :--- | :--- |
| **FR-01** | **User Registration:** Users can register with a unique email address (case-insensitive, stored normalized to lowercase), a display name, and a strong password (minimum 8 characters). Passwords must be securely hashed before persistence. | Must | `US-01` |
| **FR-02** | **User Authentication & Session Lifecycle:** Users can log in with email/password to receive a short-lived JWT access token and a rotated HttpOnly refresh token cookie, refresh their session, log out (revoking the stored refresh token), and query their own profile via `GET /api/auth/me`. | Must | `US-01`, `US-08` |
| **FR-03** | **Strict Single-User Data Isolation:** Every protected API endpoint must derive the acting user exclusively from the verified JWT subject claim (`sub`) and filter all database queries by `user_id`. Attempting to read, modify, or delete another user's resource must return `404 Not Found` (preventing resource enumeration and IDOR). | Must | `US-01`, `US-03` |
| **FR-04** | **Create Monitor:** Authenticated users can create a monitor by specifying `name` (1–120 chars), `url` (valid `http://` or `https://` URI, max 2048 chars, passing SSRF validation), `httpMethod` (`GET` or `HEAD`), `intervalSeconds` (`60`–`86400`), and `timeoutSeconds` (`1`–`30`, default `10`). New monitors start with `status = 'Pending'`, `isActive = true`, and `nextCheckAt = NOW()`. | Must | `US-02` |
| **FR-05** | **Read, Update & Delete Monitors:** Authenticated users can list their monitors with pagination and filtering (`status`, `isActive`, `search`), retrieve a single monitor's details, update editable fields (re-running validation and SSRF checks), and delete a monitor along with its cascade-deleted checks and incidents. | Must | `US-03` |
| **FR-06** | **Pause & Resume Monitors:** Authenticated users can pause an active monitor (`isActive = false`, `status = 'Paused'`) so the worker stops checking it, and resume a paused monitor (`isActive = true`, `status = 'Pending'`, `nextCheckAt = NOW()`). Pausing and resuming must be idempotent. | Must | `US-03` |
| **FR-07** | **Scheduled Background Check Execution:** The background worker must continuously discover due active monitors (`is_active = true AND next_check_at <= NOW()`), acquire a short lease (`locked_until`) to prevent overlapping checks of the same monitor, execute HTTP checks using bounded concurrency, and advance `next_check_at` after completion. | Must | `US-04` |
| **FR-08** | **Runtime SSRF Defense-in-Depth:** Before opening any outbound TCP socket during a check, the worker must validate the URL scheme (`http`/`https`), resolve DNS, reject any loopback, private, link-local, multicast, or cloud metadata IP address, connect directly to the validated IP (defeating DNS rebinding), and prevent unvalidated HTTP redirects. | Must | `US-04` |
| **FR-09** | **Health Evaluation & Check History Persistence:** An HTTP check returning status code `200`–`299` (`2xx`) is recorded as `is_up = true`. Any non-`2xx` status code, timeout, DNS failure, SSRF violation, or network error is recorded as `is_up = false` with a concise sanitized `error_message`. Every check records `response_time_ms` and `checked_at`. Users can query paginated check history with optional `from`, `to`, and `isUp` filters. | Must | `US-04`, `US-06` |
| **FR-10** | **Incident State Machine:** On each failed check, `monitors.consecutive_failures` increments by `1`. When `consecutive_failures` reaches `3` and no open incident exists for that monitor, the worker creates a new `Incident` (`status = 'Open'`, `started_at = checked_at`, `failure_count = 3`). Additional failures increment `failure_count` on the existing open incident without creating duplicates. On the first successful `2xx` check, `consecutive_failures` resets to `0`, monitor status becomes `Up`, and any `Open` incident transitions to `Resolved` (`resolved_at = checked_at`). | Must | `US-05` |
| **FR-11** | **Dashboard Summary Aggregation:** Authenticated users can retrieve a dashboard summary containing total monitor count, breakdown by status (`Up`, `Down`, `Paused`, `Pending`), active open incident count, overall 24-hour uptime percentage, overall 24-hour average response time (`ms`), and the most recent incidents across their monitors. | Must | `US-07` |
| **FR-12** | **Notification Channel Extensibility Foundation:** The PostgreSQL schema includes the `notification_channels` table linked to `users`, and the application layer defines an `INotificationDispatcher` port invoked on incident open/resolve events. In `v2.0.0`, the registered implementation is a no-op dispatcher that logs structured debug events without making external network calls. | Should | `US-08` |

---

## 6. Acceptance Criteria

### Authentication & Isolation (`FR-01` – `FR-03`)
- Registering with an already-used email (regardless of casing, e.g., `User@Example.com` vs. `user@example.com`) returns `409 Conflict` with an RFC 7807 `ProblemDetails` payload.
- Login with invalid credentials returns `401 Unauthorized` without disclosing whether the email exists.
- Accessing any `/api/monitors`, `/api/incidents`, or `/api/dashboard/summary` endpoint without a valid JWT returns `401 Unauthorized`.
- User B requesting `GET /api/monitors/{userAMonitorId}` receives `404 Not Found`.

### Monitor Configuration & Lifecycle (`FR-04` – `FR-06`)
- Submitting `httpMethod: "POST"` returns `400 Bad Request` with validation details.
- Submitting `intervalSeconds: 30` returns `400 Bad Request` (minimum is `60`).
- Submitting `timeoutSeconds: 45` returns `400 Bad Request` (maximum is `30`).
- Submitting `http://127.0.0.1:8080/health` or `http://169.254.169.254/latest/meta-data/` returns `400 Bad Request` due to SSRF policy rejection.
- Pausing a monitor prevents the worker from executing further checks until resumed.

### Worker, Health Check & Incident Engine (`FR-07` – `FR-10`)
- A target endpoint returning `200 OK` or `204 No Content` records `is_up = true` and sets monitor `status = 'Up'`.
- A target endpoint returning `302 Found`, `404 Not Found`, `500 Internal Server Error`, or exceeding `timeout_seconds` records `is_up = false`.
- After 1 or 2 consecutive failures, `consecutive_failures` is `1` or `2`, monitor status reflects the latest check (`Down`), and **0** incidents are opened.
- On the 3rd consecutive failure, exactly **1** `Open` incident is created (`failure_count = 3`).
- On the 4th consecutive failure, no second incident is created; the existing open incident's `failure_count` becomes `4`.
- On the next `200 OK` check, `consecutive_failures` resets to `0`, monitor status becomes `Up`, and the open incident transitions to `Resolved` with `resolved_at` populated.

### Dashboard & History (`FR-09`, `FR-11`)
- Check history returns results ordered by `checked_at DESC` with pagination metadata (`page`, `pageSize`, `totalCount`, `totalPages`).
- Dashboard 24-hour uptime percentage equals `(successfulChecksLast24h / totalChecksLast24h) * 100`, rounded to 2 decimal places (or `null` when zero checks exist in the last 24 hours).

---

## 7. Explicit Assumptions & Constraints

1. **HTTP `2xx` Success Rule:** Any HTTP status code in `[200, 299]` is considered healthy (`Up`). Redirect responses (`3xx`) are **not** automatically followed by default in `v2.0.0` (both for deterministic health semantics and SSRF safety), meaning a `301`/`302` response is treated as `Down` unless the user configures the final destination URL directly.
2. **HTTP Methods:** Only `GET` and `HEAD` are permitted in `v2.0.0` to guarantee read-only, side-effect-free health probes.
3. **Timing Bounds:** `interval_seconds >= 60` protects self-hosted instances and target APIs from accidental high-frequency polling abuse. `timeout_seconds` defaults to `10` and is capped at `30` to prevent worker thread/socket starvation.
4. **Incident Threshold:** The threshold of `3` consecutive failures is global and fixed in `v2.0.0` (per-monitor configurable thresholds may be added post-`v2.0.0`).
5. **Single-User Scope:** Each registered account operates in a completely isolated workspace; there is no shared admin panel or cross-user visibility in `v2.0.0`.
6. **Public/External Target Assumption:** By default, OpenPulse V2 blocks private/loopback IP ranges to prevent SSRF attacks against the host network. Self-hosted users monitoring internal LAN services would require an explicit opt-in configuration documented as a security tradeoff in [04 — Security & Threat Model](./04-security-threat-model.md).
7. **Timestamps & Time Zones:** All timestamps are stored and transmitted in UTC (`TIMESTAMPTZ` in PostgreSQL, ISO-8601 `Z` format in JSON). Local time zone formatting is handled purely in the frontend UI.
