# ADR-006: React, TypeScript, Vite, and Tailwind CSS Frontend Stack

**Status:** Accepted  
**Date:** 2026-12-14  
**Related Documents:** [System Architecture](../01-system-architecture.md) · [API Specification](../03-api-specification.md)

---

## Decision Title
Build the OpenPulse V2 web interface as a standalone **React + TypeScript + Vite + Tailwind CSS** Single-Page Application (SPA), using **TanStack Query** for server state and **React Context** for auth state — explicitly avoiding Redux and SSR frameworks.

---

## Context
OpenPulse V2's UI is an authenticated operational dashboard (Login, Register, Dashboard Summary, Monitor List, Create/Edit Monitor, Monitor Details with check history & latency charts, Settings, and Profile). Because every operational screen requires authentication (there are no public status pages or SEO-indexed marketing pages in `v2.0.0`), the frontend's primary needs are:
- Strong compile-time type safety matching the REST API contract.
- Fast development feedback and lightweight production static bundles served cleanly by Nginx in Docker Compose.
- Automatic background refetching and cache invalidation for live monitoring data.
- Accessible, responsive UI styling with minimal custom CSS overhead.

---

## Problem
Which frontend framework, build tool, styling system, and state management approach best balances developer productivity, runtime simplicity, and open-source contributor familiarity for `v2.0.0`?

---

## Considered Alternatives

### 1. Next.js (SSR / Full-Stack Meta-Framework)
- **Pros:** Great for SEO-heavy public pages and server-side rendering.
- **Cons:** Adds a Node.js runtime server container in production, complicates auth cookie forwarding between browser -> Next.js -> `.NET` API, and provides zero SEO benefit because all `v2.0.0` dashboard views are behind login.

### 2. Blazor WebAssembly / Blazor Server
- **Pros:** Single language (C#) across backend and frontend.
- **Cons:** Blazor WebAssembly ships larger initial payloads; Blazor Server maintains stateful SignalR circuits per tab; smaller open-source contributor pool for modern UI ecosystems compared to React + TypeScript.

### 3. React + Redux Toolkit
- **Pros:** Predictable global client state store.
- **Cons:** Unnecessary boilerplate for an app where >95% of state is remote server data fetched from REST endpoints (monitors, checks, incidents, dashboard summary).

### 4. React + TypeScript + Vite + Tailwind CSS + TanStack Query (Chosen)
- **Pros:** Compiles to pure static HTML/JS/CSS served by a tiny Nginx container that also reverse-proxies `/api` to `OpenPulse.Api` (eliminating CORS headaches in production). TypeScript enforces API DTO safety. TanStack Query handles caching, polling/refetching, loading states, and mutation invalidation out of the box. Tailwind CSS delivers fast, consistent, responsive dashboard styling.
- **Cons:** Requires a Node.js build stage in Docker and CI (not needed at runtime).

---

## Decision
We will build `frontend/` using:
- **React + TypeScript** (strict mode enabled)
- **Vite** (dev server with `/api` proxy + fast production static bundler)
- **Tailwind CSS** (utility-first responsive UI)
- **React Router** (client-side routing with public/protected route guards)
- **TanStack Query** (server-state fetching, caching, periodic background refresh)
- **React Hook Form + Zod** (client-side form validation mirroring FluentValidation rules)
- **AuthContext** (in-memory JWT access token + silent session restoration via `POST /api/auth/refresh` HttpOnly cookie)

No Redux or SSR framework will be added in `v2.0.0`.

---

## Consequences

### Positive
- Minimal production footprint: Nginx static container uses only a few megabytes of RAM.
- Clean separation between backend REST API and frontend client — easy to understand for contributors and ready for future alternative clients (CLI, mobile).
- Live dashboard and monitor detail views stay fresh automatically via TanStack Query polling intervals.

### Negative & Mitigations
- **No server-side rendering for future Public Status Pages (`v2.2.0+`):** Mitigated because public status pages are explicitly out of scope for `v2.0.0`, and when added later can either be rendered cleanly via SPA or served by a dedicated lightweight view without changing the API.
- **DTO drift risk between C# and TypeScript:** Mitigated by keeping `frontend/src/types/` strictly aligned with `03-api-specification.md` and verifying OpenAPI schema alignment during Stage 7 & 9.
