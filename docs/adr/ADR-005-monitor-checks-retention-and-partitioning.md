# ADR-005: `monitor_checks` Retention Policy and Future Partitioning Strategy

**Status:** Accepted  
**Date:** 2026-12-14  
**Related Documents:** [Database Design](../02-database-design.md) · [System Architecture](../01-system-architecture.md) · [ADR-002](./ADR-002-postgresql-and-ef-core.md)

---

## Decision Title
In `v2.0.0`, use a standard PostgreSQL table with a `BIGINT` identity key, composite `(monitor_id, checked_at DESC)` index, and a daily batched retention cleanup job (default `30` days), while structuring the schema cleanly for a future shift to native monthly range partitioning by `checked_at`.

---

## Context
Every active monitor generates check history records in `monitor_checks`:
- 1 monitor at 60s interval = `1,440` rows/day (~`43,200` rows/month).
- 50 monitors at 60s interval = `72,000` rows/day (~`2.16M` rows/month).
- 100 monitors at 60s interval = `144,000` rows/day (~`4.32M` rows/month).

Without a retention strategy, disk space grows indefinitely on self-hosted VPS instances and query performance degrades over time. Conversely, introducing partitioning or specialized time-series extensions too early complicates EF Core migrations and self-hosted operational maintenance.

---

## Problem
How do we prevent unbounded storage growth and keep `monitor_checks` queries fast in `v2.0.0` without prematurely over-engineering the database setup for solo/small self-hosted users?

---

## Considered Alternatives

### 1. No Retention Policy (Keep All Checks Forever)
- **Pros:** Zero cleanup code.
- **Cons:** Guarantees disk exhaustion on small VPS hosts and degrades index performance over months of operation.

### 2. TimescaleDB Hypertables from Day One
- **Pros:** Automatic time-based chunking, compression, and retention policies.
- **Cons:** Replaces standard PostgreSQL image with a heavier extension dependency, adds licensing/image-maintenance considerations, and complicates standard EF Core migrations and Testcontainers fixtures unnecessarily for `v2.0.0` scale.

### 3. Native PostgreSQL Monthly Partitioning in `v2.0.0`
- **Pros:** Instant `DROP TABLE` for expired months with zero `VACUUM` overhead.
- **Cons:** Requires composite primary key `(id, checked_at)`, raw SQL partition creation in EF Core migrations, and a background partition-provisioning scheduler (e.g., creating future month partitions ahead of time — if partition creation fails, inserts fail!). Overly complex for `v2.0.0`'s target scale (`<= 100` monitors, 30-day retention).

### 4. `BIGINT` Table + Configurable Retention + Batched Cleanup Job in `v2.0.0`, Native Monthly Partitioning Later (Chosen)
- **Pros:** Zero operational fragility in `v2.0.0` — standard EF Core migrations and stock PostgreSQL 16 image. `BIGINT` PK + `(monitor_id, checked_at DESC)` + `(checked_at)` indexes easily handle several million rows on modest hardware. Batched deletion (`10,000` rows per transaction) prevents long locks and WAL bloat. Clear upgrade trigger defined for post-`v2.0.0`.
- **Cons:** Batched `DELETE` generates dead tuples reclaimed by PostgreSQL autovacuum (acceptable at `<= 5M` rows/month, less ideal at `50M+` rows).

---

## Decision
1. **v2.0.0 Implementation:**
   - `monitor_checks` uses `BIGINT GENERATED ALWAYS AS IDENTITY` as primary key, indexed on `(monitor_id, checked_at DESC)` and `(checked_at)`.
   - Default retention is **30 days** (`Monitoring:CheckRetentionDays`, minimum `7` days).
   - `CheckRetentionCleanupService` inside `OpenPulse.Worker` runs once daily and deletes rows older than `NOW() - retention` in batches of `10,000` rows per transaction.
   - `incidents` are **never** deleted by check retention cleanup, preserving long-term outage history.
2. **Post-`v2.0.0` Scaling Trigger:**
   - When deployments routinely exceed ~`20–30 million` rows in `monitor_checks` (e.g., `500+` monitors or `180+` days retention), migrate `monitor_checks` to PostgreSQL native `PARTITION BY RANGE (checked_at)` (monthly partitions) so retention becomes an instant `DROP TABLE` operation.

---

## Consequences

### Positive
- Predictable disk usage on self-hosted instances out of the box.
- Standard PostgreSQL 16 container and standard EF Core migrations with zero partition-provisioning failure modes in `v2.0.0`.
- `incidents` remain intact as a lightweight permanent outage ledger even after raw checks age out.

### Negative & Mitigations
- **Autovacuum work during daily cleanup:** Mitigated by keeping batch sizes small (`10,000` rows) with a short pause between batches so live check inserts and dashboard reads experience negligible contention.
