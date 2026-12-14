# ADR-001: Modular Monolith with Separate Background Worker

**Status:** Accepted  
**Date:** 2026-12-14  
**Related Documents:** [System Architecture](../01-system-architecture.md) · [NFR, DevOps & Open Source](../06-nfr-devops-and-opensource.md)

---

## Decision Title
Adopt a Modular Monolith backend architecture (`OpenPulse.Api`) paired with a separate Background Worker host (`OpenPulse.Worker`) sharing a single PostgreSQL database.

---

## Context
OpenPulse V2 is a greenfield, self-hosted API monitoring platform targeting `v2.0.0`. It has two fundamentally different runtime workloads:
1. **Interactive HTTP API requests** from users managing monitors, viewing check history, and inspecting dashboards (must remain responsive with low latency).
2. **Continuous background network I/O** executing outbound HTTP `GET`/`HEAD` probes with up to 30-second timeouts, evaluating incident state machines, and running periodic retention cleanup.

Because OpenPulse V2 is self-hosted via Docker Compose by individual developers and students, operational simplicity and low memory footprint are just as important as architectural cleanliness.

---

## Problem
How should we structure the `.NET 10` backend projects and runtime deployment units so that slow external HTTP checks never degrade API responsiveness, while avoiding the operational complexity of distributed microservices?

---

## Considered Alternatives

### 1. Single Process (API + Hosted `BackgroundService` inside `OpenPulse.Api`)
- **Pros:** One container to deploy; minimal boilerplate.
- **Cons:** Couples API availability and worker execution in the same process. Heavy outbound network checks, socket exhaustion, or GC pauses from monitoring bursts can impact user-facing API latency. Scaling or restarting the worker forces an API restart (and vice versa).

### 2. Full Microservices Architecture (Separate Auth, Monitor, Probe, Incident Services + Message Broker)
- **Pros:** Independent deployment and technology freedom per service.
- **Cons:** Severe over-engineering for a `v2.0.0` self-hosted tool. Introduces a message broker (RabbitMQ/Kafka), distributed tracing requirements, eventual consistency bugs, higher RAM consumption on small VPS hosts, and steep contributor onboarding friction.

### 3. Modular Monolith with Separate Background Worker (Chosen)
- **Pros:** Clean separation of runtime concerns (`OpenPulse.Api` vs. `OpenPulse.Worker`) while sharing strongly-typed `OpenPulse.Domain`, `OpenPulse.Application`, and `OpenPulse.Infrastructure` libraries. Zero message broker required — PostgreSQL `FOR UPDATE SKIP LOCKED` coordinates work cleanly. Easy to reason about, debug, test, and run via Docker Compose.
- **Cons:** Requires deploying two lightweight `.NET 10` containers instead of one and keeping schema migrations coordinated (owned exclusively by `OpenPulse.Api`).

---

## Decision
We will implement OpenPulse V2 as a **Modular Monolith with a Separate Background Worker**, structured into five source projects (`OpenPulse.Domain`, `OpenPulse.Application`, `OpenPulse.Infrastructure`, `OpenPulse.Api`, `OpenPulse.Worker`) and two test projects (`OpenPulse.UnitTests`, `OpenPulse.IntegrationTests`).

Both hosts share the same PostgreSQL database and domain/application core. `OpenPulse.Api` serves REST traffic and owns schema migration execution, while `OpenPulse.Worker` runs the polling scheduler (`MonitorSchedulerService`) and retention cleanup job (`CheckRetentionCleanupService`).

---

## Consequences

### Positive
- Slow or failing target endpoints monitored by `OpenPulse.Worker` cannot starve HTTP threads in `OpenPulse.Api`.
- Domain rules (such as the 3-consecutive-failure incident threshold) live in one place (`OpenPulse.Domain` / `OpenPulse.Application`), eliminating duplicated logic.
- Horizontal scaling of workers is naturally supported later via PostgreSQL row leasing (`locked_until` + `FOR UPDATE SKIP LOCKED`) without architectural rewrites.
- Keeps self-hosted Docker Compose setup simple (4 lightweight containers total, no external broker).

### Negative & Mitigations
- **Two backend containers to build and monitor:** Mitigated by multi-stage Dockerfiles sharing the same solution layer cache and standardized `/health` checks.
- **Shared database coupling:** Mitigated by strict EF Core schema ownership in `OpenPulse.Infrastructure` and atomic transactions around check/incident writes.
