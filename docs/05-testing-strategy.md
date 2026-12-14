# 05 — Testing Strategy

**Project:** OpenPulse V2  
**Test Framework:** xUnit, FluentAssertions (or built-in xUnit assertions), Testcontainers for .NET (`Testcontainers.PostgreSql`), `WebApplicationFactory`  
**Status:** Stage 1 — Architecture & Design  
**Related Documents:** [PRD & MVP Scope](./00-prd-and-mvp-scope.md) · [System Architecture](./01-system-architecture.md) · [Security & Threat Model](./04-security-threat-model.md)

---

## 1. Testing Pyramid & Philosophy

OpenPulse V2 follows a pragmatic, high-confidence testing pyramid designed to catch business rule regressions, SQL/EF Core incompatibilities, concurrency bugs, and security flaws automatically on every Pull Request:

```mermaid
flowchart TB
    Sec["Security & End-to-End API Verification\nAuth · IDOR · SSRF Payload Suite · Rate Limiting"]
    Int["Integration & Worker Tests (OpenPulse.IntegrationTests)\nWebApplicationFactory · Real PostgreSQL (Testcontainers) · Mocked HttpMessageHandler"]
    Unit["Unit Tests (OpenPulse.UnitTests)\nDomain State Transitions · Incident Rules · Uptime Math · Validators · SSRF IP Classifier"]

    Sec --- Int --- Unit
```

### Core Testing Principles
- **Real PostgreSQL for Integration Tests:** Never substitute EF Core's InMemory provider or SQLite for PostgreSQL integration tests. PostgreSQL-specific features (`FOR UPDATE SKIP LOCKED`, partial unique index `ux_incidents_monitor_open`, `CHECK` constraints, `TIMESTAMPTZ`, `JSONB`) must be verified against a real PostgreSQL container via **Testcontainers for .NET**.
- **Zero External Internet Dependency:** Worker and API tests never hit live public websites. Outbound HTTP responses are controlled deterministically via custom/mocked `HttpMessageHandler` stubs and local test doubles.
- **Deterministic Time:** All domain and application services consume `TimeProvider` (or `IDateTimeProvider`) so 24-hour uptime windows, check scheduling, lease expiry, and token expiration are tested without `Task.Delay` flakiness.

---

## 2. Test Suites Breakdown

### 2.1 Unit Tests (`tests/OpenPulse.UnitTests`)
Fast, pure in-memory tests running in milliseconds with zero Docker/DB dependencies.

| Test Area | Key Scenarios Covered |
| :--- | :--- |
| **Domain Entity Invariants** | Monitor creation defaults (`Pending`, `isActive = true`, `consecutiveFailures = 0`); `Pause()` and `Resume()` idempotency and state transitions. |
| **Incident State Machine** | Failure #1 (`consecutiveFailures = 1`, no incident); Failure #2 (`consecutiveFailures = 2`, no incident); Failure #3 (creates 1 `Open` incident with `failureCount = 3`); Failure #4+ (increments existing incident's `failureCount`, never creates a duplicate); First `2xx` check after incident (resets `consecutiveFailures = 0`, marks incident `Resolved` with `resolvedAt`). |
| **HTTP Status Classification** | Boundary tests: `199` = Down, `200` = Up, `204` = Up, `299` = Up, `300` = Down, `301`/`302` = Down, `400` = Down, `500` = Down, `null` (timeout/error) = Down. |
| **Metrics & Uptime Math** | 24-hour uptime % calculation (all up = `100.00`, all down = `0.00`, mixed precision rounding to 2 decimals, zero checks = `null`); average response time calculation. |
| **FluentValidation Rules** | Register/Login payload rules; Monitor `name` length, `url` format, `httpMethod` (`GET`/`HEAD` allowed; `POST`/`PUT`/`DELETE` rejected), `intervalSeconds` (`59` rejected, `60` accepted, `86401` rejected), `timeoutSeconds` (`0` rejected, `1` accepted, `10` default, `30` accepted, `31` rejected). |
| **SSRF IP & Host Classifier** | Unit tests for every CIDR range: `127.0.0.1`, `127.255.255.254`, `::1`, `10.0.0.1`, `172.16.0.1`, `172.31.255.254`, `192.168.1.1`, `169.254.169.254`, `100.64.0.1`, `0.0.0.0`, `fc00::1`, `fe80::1`, `::ffff:127.0.0.1`, `::ffff:169.254.169.254`, `localhost`, `api.internal`, versus valid public IPs (`93.184.216.34`, `1.1.1.1`, `2606:2800:220:1:248:1893:25c8:1946`). |

---

### 2.2 Integration Tests (`tests/OpenPulse.IntegrationTests`)
Executed via `WebApplicationFactory<Program>` connected to an ephemeral **Testcontainers PostgreSQL** instance with EF Core migrations applied automatically on fixture startup.

| Test Area | Key Scenarios Covered |
| :--- | :--- |
| **EF Core Migrations & Schema Constraints** | Migrations apply cleanly on a fresh PostgreSQL database; DB `CHECK` constraints reject invalid `http_method`, `interval_seconds < 60`, `timeout_seconds > 30`; partial unique index `ux_incidents_monitor_open` physically blocks inserting two `Open` incidents for the same `monitor_id`. |
| **Auth Lifecycle** | Register (`201`), duplicate email with different casing (`409`), login (`200` + HttpOnly refresh cookie), refresh token rotation (`200`), reuse of old rotated refresh token (`401`), logout revokes token (`204`), `/api/auth/me` returns expected user (`200`). |
| **Monitors CRUD & Pause/Resume** | Create (`201`), paginated list with `status`/`isActive`/`search` filters (`200`), get single monitor (`200`), update (`200`), pause (`200`), resume (`200`), delete (`204` cascading `monitor_checks` and `incidents`). |
| **Checks & Incidents Querying** | Paginated check history ordering (`checked_at DESC`), `from`/`to`/`isUp` filtering, invalid date range (`400`); global `/api/incidents` and scoped `/api/monitors/{id}/incidents` filtering by `Open`/`Resolved`. |
| **Dashboard Summary** | Verifies accurate aggregation of `totalMonitors`, status counts, `activeIncidentsCount`, `uptime24hPercent`, `averageResponseTime24hMs`, and `recentIncidents` scoped strictly to the authenticated user. |
| **ProblemDetails Contract** | Verifies validation failures, 404s, 409s, and unexpected errors return valid RFC 7807 `application/problem+json` without leaking stack traces. |

---

### 2.3 Worker Tests (`tests/OpenPulse.IntegrationTests/Worker`)
Tests the background monitoring engine against a real PostgreSQL container and a controlled mocked `HttpMessageHandler`.

| Test Area | Key Scenarios Covered |
| :--- | :--- |
| **Due-Monitor Scheduling & Leasing** | Only active monitors with `next_check_at <= NOW()` and expired/null `locked_until` are claimed; paused monitors and future monitors are skipped. |
| **Concurrency & No Overlap** | Two concurrent claim calls against the same due monitor only grant the lease to one caller (`FOR UPDATE SKIP LOCKED`); semaphore enforces configured `MaxConcurrentChecks` ceiling. |
| **HTTP Outcomes** | Mocked `200 OK` / `204 No Content` -> `is_up = true`; mocked `500`, `404`, `302` -> `is_up = false`; simulated `TaskCanceledException` timeout -> `is_up = false` with sanitized timeout message; simulated `HttpRequestException` -> `is_up = false`. |
| **End-to-End Incident Lifecycle** | Executing 3 failing worker cycles opens 1 `Open` incident (`failure_count = 3`); a 4th failing cycle updates `failure_count = 4` without creating a second incident; a 5th `200 OK` cycle resolves the incident and resets `consecutive_failures = 0`. |
| **Retention Cleanup Job** | Inserts checks older and newer than the retention cutoff; verifies cleanup deletes only expired rows in batches without affecting recent rows or `incidents`. |

---

### 2.4 Security Tests (`tests/OpenPulse.IntegrationTests/Security`)
Dedicated automated security regression suite executed in CI alongside integration tests.

| Test Area | Key Scenarios Covered |
| :--- | :--- |
| **Unauthenticated Access (`401`)** | Every protected route (`/api/auth/me`, `/api/monitors/**`, `/api/incidents`, `/api/dashboard/summary`) rejects missing, expired, tampered-signature, or malformed JWTs with `401 Unauthorized`. |
| **Cross-User IDOR Isolation (`404`)** | User A creates monitors, checks, and incidents. User B attempts `GET`, `PUT`, `DELETE`, `POST /pause`, `POST /resume`, `GET /checks`, and `GET /incidents` using User A's monitor UUID -> every request returns `404 Not Found`. User B's `GET /api/monitors`, `GET /api/incidents`, and `GET /api/dashboard/summary` contain zero rows from User A. |
| **SSRF Payload Suite** | Attempts to create/update monitors AND execute worker checks against: `http://localhost/admin`, `http://127.0.0.1:8080`, `http://[::1]/`, `http://10.0.0.5/`, `http://172.16.0.10/`, `http://192.168.1.1/`, `http://169.254.169.254/latest/meta-data/`, `http://[::ffff:127.0.0.1]/`, `file:///etc/passwd`, `ftp://example.com`, and a mock endpoint returning `302 Location: http://169.254.169.254/`. All blocked cleanly. |
| **Rate Limiting (`429`)** | Exceeding the configured threshold on `POST /api/auth/login` triggers `429 Too Many Requests`. |
| **Password Hash & Log Hygiene** | Confirms `users.password_hash` never contains plaintext password and API responses never expose `passwordHash` or `refreshTokenHash`. |

---

## 3. Requirements Traceability Matrix (`FR-01` – `FR-12`)

| Req ID | Requirement Summary | Automated Test Coverage | Test Layer |
| :--- | :--- | :--- | :--- |
| **FR-01** | User registration, email normalization, password hashing | `Register_ValidPayload_CreatesHashedUser`, `Register_DuplicateEmailCaseInsensitive_Returns409`, `RegisterValidator_WeakPassword_Fails` | Unit + Integration |
| **FR-02** | Login, JWT access token, HttpOnly refresh rotation, logout, `/api/auth/me` | `Login_ValidCredentials_IssuesJwtAndCookie`, `Login_WrongPassword_Returns401`, `Refresh_RotatesTokenAndInvalidatesPrevious`, `Logout_RevokesRefreshToken`, `Me_ReturnsCurrentUser` | Integration |
| **FR-03** | Strict per-user isolation (IDOR prevention) | `Idor_UserBCannotReadUpdateDeletePauseResumeUserAMonitor`, `Idor_UserBCannotReadUserAChecksOrIncidents`, `Dashboard_ExcludesOtherUsersData` | Security (Integration) |
| **FR-04** | Create monitor (`GET`/`HEAD`, interval `>= 60s`, timeout `1`–`30s`, SSRF pre-check) | `CreateMonitorValidator_EnforcesMethodIntervalTimeoutBounds`, `CreateMonitor_ValidRequest_Returns201Pending`, `CreateMonitor_SsrfUrl_Returns400` | Unit + Integration + Security |
| **FR-05** | List (paginated/filtered), get, update, delete monitors | `ListMonitors_FiltersByStatusActiveSearchAndPaginates`, `UpdateMonitor_PersistsChanges`, `DeleteMonitor_CascadesChecksAndIncidents` | Integration |
| **FR-06** | Pause and resume monitors (idempotent) | `Pause_SetsPausedAndInactiveIdempotently`, `Resume_SetsPendingAndNextCheckNow`, `Worker_SkipsPausedMonitors` | Unit + Integration + Worker |
| **FR-07** | Worker scheduling, leasing, bounded concurrency | `Worker_ClaimsOnlyDueActiveMonitors`, `Worker_ConcurrentClaim_PreventsOverlapViaSkipLocked`, `Worker_RespectsMaxConcurrentChecksSemaphore` | Worker (Integration) |
| **FR-08** | Runtime SSRF defense-in-depth (`ConnectCallback`, no redirects) | `SsrfIpClassifier_BlocksAllPrivateLoopbackMetadataRanges`, `Worker_BlocksDnsResolvedPrivateIp`, `Worker_DoesNotFollow302RedirectToMetadataIp` | Unit + Worker + Security |
| **FR-09** | `2xx` = Up / else = Down, check persistence & filtered history | `StatusClassifier_2xxUpAllOthersDown`, `Worker_PersistsStatusLatencyAndSanitizedError`, `GetChecks_FiltersByDateRangeAndIsUp` | Unit + Worker + Integration |
| **FR-10** | Incident open at 3 consecutive failures, max 1 open, auto-resolve on `2xx` | `IncidentStateMachine_OpensExactlyAtThreeFailures`, `IncidentStateMachine_NeverCreatesDuplicateOpenIncident`, `DbUniqueIndex_RejectsSecondOpenIncident`, `Worker_AutoResolvesIncidentOnFirst2xx` | Unit + Worker + Integration |
| **FR-11** | Dashboard summary aggregation (counts, 24h uptime %, avg latency) | `UptimeCalculator_HandlesZeroAndMixedChecks`, `DashboardSummary_ReturnsAccurateCountsAnd24hMetrics` | Unit + Integration |
| **FR-12** | `notification_channels` table & `INotificationDispatcher` boundary | `Migrations_CreateNotificationChannelsTableWithConstraints`, `Worker_InvokesNotificationDispatcherOnIncidentOpenAndResolve` | Integration + Worker |
