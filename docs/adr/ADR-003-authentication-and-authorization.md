# ADR-003: Authentication, Session Management, and Single-User Authorization

**Status:** Accepted  
**Date:** 2026-12-14  
**Related Documents:** [API Specification](../03-api-specification.md) · [Security & Threat Model](../04-security-threat-model.md) · [Database Design](../02-database-design.md)

---

## Decision Title
Use ASP.NET Core `PasswordHasher<User>` (PBKDF2-HMAC-SHA512) for password storage, short-lived JWT Bearer access tokens stored in memory, rotated `HttpOnly` refresh token cookies stored hashed in PostgreSQL, and strict single-user `user_id` ownership enforcement returning `404 Not Found` on cross-user access.

---

## Context
OpenPulse V2 serves a React SPA frontend communicating with an ASP.NET Core Web API. In `v2.0.0`, every user operates in a strictly isolated personal workspace (no Teams, Organizations, or RBAC). The authentication design must:
- Protect credentials against offline cracking if the database is leaked.
- Minimize XSS token-theft impact in the browser.
- Support real server-side logout/session revocation without introducing Redis.
- Eliminate Broken Object Level Authorization (IDOR) across all endpoints.

---

## Problem
How should OpenPulse V2 implement authentication, session lifecycle, and authorization cleanly within a 5-table PostgreSQL schema and a `.NET 10` + React stack?

---

## Considered Alternatives

### 1. Long-Lived JWT Stored in `localStorage`
- **Pros:** Trivial frontend setup.
- **Cons:** Any XSS vulnerability can exfiltrate the long-lived token permanently. Logout cannot truly revoke a stateless JWT without a token blocklist.

### 2. Server-Side Cookie Sessions Only (ASP.NET Core Cookie Auth + Distributed Cache)
- **Pros:** Immune to `localStorage` theft.
- **Cons:** Requires CSRF token plumbing on every mutating endpoint and makes future API/CLI client usage less ergonomic.

### 3. External Identity Provider (Keycloak / Auth0 / OIDC Only)
- **Pros:** Offloads credential management.
- **Cons:** Breaks the goal of a lightweight, self-contained Docker Compose setup for solo developers and students.

### 4. Short-Lived In-Memory JWT Access Token + Rotated `HttpOnly` Refresh Cookie (Chosen)
- **Pros:** Access token (15-minute TTL) lives only in React memory (never `localStorage`), limiting XSS exposure. Refresh token (7-day TTL) lives in an `HttpOnly`, `Secure`, `SameSite=Strict` cookie scoped strictly to `/api/auth`, preventing JavaScript access and mitigating CSRF. Storing only `refresh_token_hash` (SHA-256) and `refresh_token_expires_at` on `users` enables immediate server-side revocation on `/api/auth/logout` and refresh rotation with zero extra tables or Redis dependency.
- **Cons:** Storing a single `refresh_token_hash` per user in `v2.0.0` supports one active refresh session per user at a time (logging in on a second device rotates the stored token).

---

## Decision
1. **Password Hashing:** Use ASP.NET Core's built-in `IPasswordHasher<User>` (PBKDF2 with HMAC-SHA512, 128-bit random salt, 256-bit subkey, high iteration count) — battle-tested, OWASP-compliant, and zero third-party crypto dependency.
2. **Access & Refresh Tokens:** Issue a 15-minute `HS256` JWT access token (`sub`, `email`, `jti`, `iat`, `exp`) paired with a 7-day cryptographically random refresh token in an `HttpOnly; Secure; SameSite=Strict; Path=/api/auth` cookie. Persist only the SHA-256 hash in `users.refresh_token_hash`.
3. **Authorization & IDOR Policy:** Resolve the acting user solely from the verified JWT `sub` claim via `ICurrentUserService`. Filter every resource query by `user_id == currentUserId`. Return `404 Not Found` whenever a requested resource does not exist or belongs to another user.

---

## Consequences

### Positive
- Strong defense against credential leaks, XSS token persistence, CSRF, and IDOR enumeration.
- Real logout revocation works out of the box using PostgreSQL alone.
- Clean Bearer token contract keeps the API ready for future CLI or personal API token extensions.

### Negative & Mitigations
- **Single active refresh session per user in `v2.0.0`:** Acceptable for `v2.0.0` single-user MVP; if multi-device persistent sessions are desired post-`v2.0.0`, extracting a dedicated `user_sessions` / `refresh_tokens` table is a straightforward, additive migration.
- **Requires explicit CORS origin configuration (no wildcard `*`)** when cookies are sent cross-origin in development: Mitigated by same-origin `/api` proxying via Vite dev server and Nginx in Docker Compose, plus strict `Cors:AllowedOrigins` configuration.
