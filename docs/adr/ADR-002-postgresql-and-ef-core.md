# ADR-002: PostgreSQL and Entity Framework Core for Persistence

**Status:** Accepted  
**Date:** 2026-12-14  
**Related Documents:** [Database Design](../02-database-design.md) · [Testing Strategy](../05-testing-strategy.md) · [ADR-005](./ADR-005-monitor-checks-retention-and-partitioning.md)

---

## Decision Title
Use PostgreSQL as the single relational database and Entity Framework Core (`Npgsql.EntityFrameworkCore.PostgreSQL`) as the data access layer, without adding a generic repository abstraction.

---

## Context
OpenPulse V2 stores strongly relational entities (`users`, `monitors`, `incidents`, `notification_channels`) alongside an append-only check history table (`monitor_checks`). It also requires:
- Database-enforced invariants (e.g., at most one `Open` incident per monitor).
- Concurrency-safe due-monitor claiming for the background worker.
- Real-database automated integration testing in CI.
- First-class self-hosting support via Docker.

---

## Problem
Which database engine and `.NET 10` data access pattern provide strong transactional integrity, rich indexing/constraint primitives, clean maintainability, and realistic testability without unnecessary abstraction layers?

---

## Considered Alternatives

### 1. SQLite
- **Pros:** Zero external database container; single file on disk.
- **Cons:** Poor concurrent write throughput when `OpenPulse.Api` and `OpenPulse.Worker` write simultaneously (database-level write locking); lacks `FOR UPDATE SKIP LOCKED`, native range partitioning for future growth, and `JSONB`.

### 2. PostgreSQL + Dapper Only (Raw SQL Everywhere)
- **Pros:** Full control over SQL and minimal runtime overhead.
- **Cons:** Manual mapping and migration tooling for every CRUD endpoint slows development, increases boilerplate, and makes schema refactors more error-prone.

### 3. PostgreSQL + EF Core Wrapped in Generic `IRepository<T>` / `IUnitOfWork`
- **Pros:** Familiar pattern in legacy enterprise templates.
- **Cons:** Redundant abstraction because EF Core's `DbContext` and `DbSet<T>` already implement Unit of Work and Repository. Generic repositories obscure projection (`Select`), pagination, and PostgreSQL-specific optimizations.

### 4. PostgreSQL + EF Core Directly via `IApplicationDbContext` + Focused Ports for Raw SQL (Chosen)
- **Pros:** Strongly-typed LINQ queries, automatic parameterized SQL (preventing SQL injection), code-first migrations, native PostgreSQL features via Npgsql (partial unique indexes, `CHECK` constraints, `JSONB`, `TIMESTAMPTZ`), and the ability to drop into parameterized SQL for `FOR UPDATE SKIP LOCKED` behind a small `IMonitorLeaseStore` port. Seamlessly tested with `Testcontainers.PostgreSql`.
- **Cons:** Requires developers to understand EF Core query generation (e.g., `AsNoTracking()` for read paths and avoiding N+1 queries).

---

## Decision
OpenPulse V2 will use **PostgreSQL** as its sole persistence store and **Entity Framework Core** (`Npgsql`) as the primary ORM. `OpenPulse.Application` will access persistence through a lean `IApplicationDbContext` interface and specialized ports (such as `IMonitorLeaseStore`) where PostgreSQL-specific locking SQL is needed. Generic repository wrappers will not be introduced.

---

## Consequences

### Positive
- Enforces critical business invariants directly in PostgreSQL (`ux_incidents_monitor_open`, `CHECK` constraints on `http_method`, `interval_seconds`, `timeout_seconds`, and `incidents` resolution consistency).
- Enables safe, lock-contention-free worker scheduling via `FOR UPDATE SKIP LOCKED`.
- Provides high-fidelity CI verification via **Testcontainers for .NET** running real PostgreSQL containers.
- Supports a smooth future migration path to native monthly partitioning on `monitor_checks` (see [ADR-005](./ADR-005-monitor-checks-retention-and-partitioning.md)).

### Negative & Mitigations
- **Risk of suboptimal ORM queries:** Mitigated by mandatory `AsNoTracking()` on read queries, explicit DTO projections (`.Select(...)`), and `EXPLAIN ANALYZE` verification on dashboard and check history queries in Stage 6 & 8.
- **Requires a database container in Docker Compose:** Standard and expected for a production-grade self-hosted web platform.
