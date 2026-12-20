# 07 — Stage 8 Security Hardening & Test Verification Report

**Project:** OpenPulse V2  
**Stage:** Stage 8 — Security Hardening, Security Tests & Performance Verification  
**Target Release:** `v2.0.0`  
**Related Documents:** [Security & Threat Model](./04-security-threat-model.md) · [Testing Strategy](./05-testing-strategy.md) · [NFR, DevOps & Open Source](./06-nfr-devops-and-opensource.md) · [ADR-004](./adr/ADR-004-ssrf-defense-in-depth.md)

---

## 1. Application Security (AppSec) Audit & Hardening Summary

| Control Area | Hardening Applied / Verified | Implementation Location |
| :--- | :--- | :--- |
| **SSRF Defense-in-Depth (Input + Socket)** | Normalized IPv6 brackets, unwrapped IPv4-mapped IPv6 (`IsIPv4MappedToIPv6` -> `MapToIPv4()`), blocked loopback (`127.0.0.0/8`, `::1`), unspecified (`0.0.0.0/8`, `::`), RFC 1918 private (`10/8`, `172.16/12`, `192.168/16`), CGNAT (`100.64/10`), link-local / cloud metadata (`169.254/16`, `fe80::/10`), IPv6 ULA (`fc00::/7`), multicast/broadcast, deprecated IPv4-compatible IPv6 (`::/96`), NAT64 (`64:ff9b::/96`, `64:ff9b:1::/48`), 6to4 (`2002::/16`), embedded URL credentials (`user:pass@` and `@` parser confusion), non-`http`/`https` schemes, internal hostnames, and sensitive internal ports (`22`, `23`, `25`, `53`, `1433`, `2375`, `2376`, `3306`, `5432`, `5433`, `6379`, `9200`, `11211`, `27017`). Enforced both in API pre-validation AND inside `SocketsHttpHandler.ConnectCallback` (port + every DNS-resolved IP). | `src/OpenPulse.Application/Common/Security/SsrfUrlPreValidator.cs`, `src/OpenPulse.Infrastructure/Monitoring/SsrfProtectedSocketsHandlerFactory.cs`, `src/OpenPulse.Infrastructure/Monitoring/HttpMonitorCheckExecutor.cs` |
| **Redirect & Memory Exhaustion Guard** | Confirmed `AllowAutoRedirect = false`, `UseCookies = false`, `AutomaticDecompression = DecompressionMethods.None`, `MaxConnectionsPerServer = 10`, `HttpCompletionOption.ResponseHeadersRead` (zero unbounded body buffering), and strict per-monitor linked `CancellationTokenSource` timeout enforcement. | `src/OpenPulse.Infrastructure/Monitoring/SsrfProtectedSocketsHandlerFactory.cs`, `src/OpenPulse.Infrastructure/Monitoring/HttpMonitorCheckExecutor.cs` |
| **Rate Limiting (`429 ProblemDetails`)** | Configured options-driven ASP.NET Core `AddRateLimiter` with `auth-strict` (default `10 req/min` per client IP on `/api/auth/register`, `/api/auth/login`, `/api/auth/refresh`) and `api-general` (default `120 req/min` per authenticated user `sub` claim across protected endpoints). Exceeded requests return HTTP `429 Too Many Requests`, `Retry-After` header, and RFC 7807 `application/problem+json` body with `traceId`. | `src/OpenPulse.Api/Configuration/RateLimitingOptions.cs`, `src/OpenPulse.Api/Program.cs`, `src/OpenPulse.Api/Endpoints/*.cs` |
| **HTTP Security Headers** | Added `SecurityHeadersMiddleware` using `Response.OnStarting` so every API response (including `401`, `404`, `429`, `500`) emits `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`, and `Permissions-Policy`. | `src/OpenPulse.Api/Middleware/SecurityHeadersMiddleware.cs` |
| **Fail-Fast Startup Validation** | Enforced `.ValidateOnStart()` on `JwtOptions` in `OpenPulse.Api` so missing or weak (`< 32` bytes for HS256) signing keys fail immediately at host boot rather than lazily on the first HTTP request. Added startup CORS validation rejecting wildcard `*` when `AllowCredentials()` is enabled. | `src/OpenPulse.Api/Program.cs` |
| **Safe Logging & Secret Hygiene** | Audited every `ILogger` statement across `OpenPulse.Api`, `OpenPulse.Application`, `OpenPulse.Infrastructure`, and `OpenPulse.Worker`. Confirmed zero passwords, JWT access tokens, refresh tokens, `Authorization` headers, or database connection strings are logged. Confirmed `.env` and `frontend/.env` remain ignored by Git. | Audited across `src/**` |

---

## 2. Requirements Traceability Matrix (`FR-01` – `FR-12`)

| Req ID | Requirement Summary | Implemented Automated Test Coverage | Layer | Status |
| :--- | :--- | :--- | :--- | :--- |
| **FR-01** | User registration, case-insensitive email uniqueness, password hashing | `UserTests`, `ValidatorTests`, `AuthAndMonitorApiTests.AuthFlow_RegisterLoginRefreshMeAndLogout_WorksEndToEnd`, `AuthAndMonitorApiTests.Register_DuplicateEmailCaseInsensitive_Returns409Conflict` | Unit + Integration | Verified |
| **FR-02** | Login, JWT access token, HttpOnly refresh cookie rotation, logout, `/api/auth/me` | `ApplicationServiceUnitTests`, `AuthAndMonitorApiTests.AuthFlow_RegisterLoginRefreshMeAndLogout_WorksEndToEnd`, `SecurityHardeningIntegrationTests.ProtectedEndpoints_RejectMissingTamperedAndExpiredJwtsWith401`, `RateLimitingIntegrationTests` | Unit + Integration + Security | Verified |
| **FR-03** | Strict per-user data isolation (IDOR prevention) | `SecurityHardeningIntegrationTests.CrossUserIdorMatrix_UserBCannotAccessOrMutateAnyResourceOwnedByUserA`, `IncidentAndDashboardIntegrationTests.DashboardAndIncidentsEndpoints_ReturnAccurateMetrics_AndEnforceStrictUserIdorIsolation` | Security (Integration) | Verified |
| **FR-04** | Monitor creation (`GET`/`HEAD`, interval `>= 60s`, timeout `1`–`30s`, SSRF pre-validation) | `MonitorTests`, `ValidatorTests`, `SsrfSecurityMatrixTests`, `SecurityHardeningIntegrationTests.MonitorCreateAndUpdate_RejectSsrfPayloadsWith400ProblemDetails` | Unit + Integration + Security | Verified |
| **FR-05** | Paginated/filtered monitor list, details, update, cascade delete | `AuthAndMonitorApiTests.MonitorCrudAndPauseResumeLifecycle_WorksEndToEndAgainstPostgreSql`, `PostgreSqlPersistenceTests` | Integration | Verified |
| **FR-06** | Idempotent monitor pause & resume; worker skips paused targets | `MonitorTests`, `AuthAndMonitorApiTests`, `MonitoringEngineIntegrationTests.SchedulerCycle_ExecutesActiveDueMonitor_PersistsCheck_AndSkipsPausedAndFutureMonitors` | Unit + Integration + Worker | Verified |
| **FR-07** | Due-monitor scheduling, `FOR UPDATE SKIP LOCKED` leasing, bounded `SemaphoreSlim` concurrency | `MonitoringEngineIntegrationTests`, `PerformanceAndConcurrencyTests.WorkerCycle_50DueMonitorsWithMaxConcurrency10_StaysBoundedAndPersistsAllChecks` | Worker + Performance (Integration) | Verified |
| **FR-08** | Runtime SSRF defense-in-depth (`ConnectCallback`, IPv4-mapped IPv6, port guard, `AllowAutoRedirect = false`) | `MonitorCheckExecutorTests`, `SsrfSecurityMatrixTests.PreValidator_BlocksCompleteSsrfPayloadMatrix`, `SsrfSecurityMatrixTests.ConnectCallbackGuard_BlocksDnsResolutionToBlockedAndMappedIpv6Ranges`, `SsrfSecurityMatrixTests.ConnectCallbackGuard_BlocksSensitiveInternalPortsAtSocketLayer` | Unit + Security | Verified |
| **FR-09** | Strict `2xx` = Up classification, check persistence, paginated/filtered history | `IncidentLifecycleTests`, `MonitorCheckExecutorTests`, `MonitoringEngineIntegrationTests`, `PerformanceAndConcurrencyTests` | Unit + Worker + Integration | Verified |
| **FR-10** | Incident open at 3 consecutive failures, max 1 open (domain + DB partial unique index), auto-resolve on `2xx` | `IncidentLifecycleTests`, `IncidentCoordinatorAndDashboardTests`, `PostgreSqlPersistenceTests`, `IncidentAndDashboardIntegrationTests.WorkerIncidentLifecycle_OpensAtThreeFailures_AvoidsDuplicates_AndAutoResolvesOnRecovery` | Unit + Worker + Integration | Verified |
| **FR-11** | Dashboard summary aggregation (counts, 24h uptime %, 24h avg latency, empty-state null safety) | `IncidentCoordinatorAndDashboardTests`, `IncidentAndDashboardIntegrationTests`, `frontend/src/test/dashboardEmptyState.test.tsx`, `PerformanceAndConcurrencyTests` | Unit + Integration + Frontend | Verified |
| **FR-12** | `notification_channels` schema + `INotificationDispatcher` fault-isolated boundary | `NotificationChannelTests`, `PostgreSqlPersistenceTests`, `IncidentCoordinatorAndDashboardTests` | Unit + Integration | Verified |

---

## 3. Reproducible Local Performance & Concurrency Results

> [!NOTE]
> **Environment Disclaimer:** The numbers below were measured on a single local developer workstation running **Windows 11 + Docker Desktop (WSL2, 7.61 GB container memory limit) + PostgreSQL 17 (`postgres:17-alpine` via Testcontainers) + `.NET 10`**. They validate bounded concurrency, index usage, and local NFR compliance — they are **not** production capacity claims.

### 3.1 Worker Bounded Concurrency & Throughput (`PerformanceAndConcurrencyTests`)
- **Scenario:** 50 active due monitors in real PostgreSQL 17, mocked HTTP probe with `25 ms` simulated latency, `MaxConcurrency = 10`, `BatchSize = 50`.
- **Measured Results:**
  - Claimed & executed monitors: **`50 / 50`** (`Succeeded = 50`, `Failed = 0`, `OpenIncidents = 0`)
  - Configured concurrency ceiling: **`10`**
  - Observed peak concurrent in-flight probes (`Interlocked` tracking): **`10`** (strictly bounded, never exceeded)
  - Total cycle duration (atomic `FOR UPDATE SKIP LOCKED` lease claim + 50 concurrent probes + 50 isolated DB commits): **`402 ms`**
  - Persisted `monitor_checks` rows: **`50`** (zero race conditions, zero lost writes)

### 3.2 API & Dashboard Query Latency + PostgreSQL Index Verification
- **Scenario:** 20 monitors + **1,200 `monitor_checks` rows** (60 checks/monitor across 24 hours) + 1 open incident seeded into Testcontainers PostgreSQL 17, 1 warmup request followed by 5 timed steady-state iterations.
- **Measured Results:**
  - `GET /api/dashboard/summary`: **avg `14.14 ms`**, **max `26.79 ms`**
  - `GET /api/monitors/{id}/checks?page=1&pageSize=20`: **avg `6.96 ms`**, **max `8.70 ms`**
- **Verified PostgreSQL Query Plan (`EXPLAIN`):**
  ```text
  Limit  (cost=0.28..16.30 rows=20 width=23)
    ->  Index Scan using ix_monitor_checks_monitor_id_checked_at on monitor_checks  (cost=0.28..48.34 rows=60 width=23)
          Index Cond: (monitor_id = '<uuid>'::uuid)
  ```
  Confirmed direct **Index Scan** on composite index `ix_monitor_checks_monitor_id_checked_at` (`monitor_id ASC, checked_at DESC`) with zero full-table sequential scan.

---

## 4. Test Suite Totals (Stage 8 Verification)

- **Backend Unit Tests (`OpenPulse.UnitTests`):** `212 / 212` passed
- **Backend Integration, Worker, Security & Performance Tests (`OpenPulse.IntegrationTests`):** `49 / 49` passed (real PostgreSQL 17 via Testcontainers)
- **Total `.NET` Automated Tests:** **`261 / 261` passed** (`0` build warnings, `0` build errors)
- **Frontend Automated Tests (`Vitest`):** **`9 / 9` passed** (`tsc --noEmit` `0` errors, `oxlint` `0` warnings / `0` errors, `vite build` clean)
