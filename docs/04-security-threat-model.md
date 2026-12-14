# 04 — Security Architecture & Threat Model

**Project:** OpenPulse V2  
**Target Release:** `v2.0.0`  
**Status:** Stage 1 — Architecture & Design  
**Related ADRs:** [ADR-003](./adr/ADR-003-authentication-and-authorization.md) · [ADR-004](./adr/ADR-004-ssrf-defense-in-depth.md)

---

## 1. Threat Model Overview

Because OpenPulse V2 is a self-hosted monitoring platform whose core purpose is to accept user-supplied URLs and perform outbound HTTP requests from the server, its highest-severity attack surfaces are:

1. **Server-Side Request Forgery (SSRF)** — abusing the monitoring worker to probe internal Docker containers, localhost admin services, private corporate networks, or cloud instance metadata endpoints (`169.254.169.254`).
2. **Broken Object Level Authorization (BOLA / IDOR)** — accessing, modifying, pausing, or deleting another user's monitors, check logs, or incidents.
3. **Authentication & Session Attacks** — credential stuffing, weak password storage, JWT theft via XSS, or unrevoked refresh tokens.
4. **Denial of Service / Resource Exhaustion** — slowloris target endpoints, multi-gigabyte response payloads, redirect loops, or high-frequency API abuse.
5. **Injection & Data Exposure** — SQL injection, secret leakage in Git or container logs, and overly verbose error responses.

---

## 2. Authentication vs. Authorization & IDOR Prevention

### 2.1 Authentication ("Who are you?")
- **Password Hashing:** Passwords are never stored in plaintext or fast hashes. OpenPulse V2 uses ASP.NET Core's `IPasswordHasher<User>` (PBKDF2 with HMAC-SHA512, unique 128-bit cryptographic salt per user, 256-bit subkey, high iteration count).
- **Access Tokens:** Short-lived **JWT Bearer tokens** (15-minute expiration) signed with HMAC-SHA256 (`HS256`) using a cryptographically random secret (`>= 256` bits) supplied exclusively via environment variables. Stored **in memory** on the React client (never in `localStorage`) to reduce XSS exposure.
- **Refresh Tokens:** Opaque cryptographically random 256-bit tokens delivered via an `HttpOnly`, `Secure` (in HTTPS/production), `SameSite=Strict` cookie (`openpulse_refresh_token`) scoped to `/api/auth`. Only the SHA-256 hash (`refresh_token_hash`) and `refresh_token_expires_at` (7-day TTL) are persisted on `users`. Every `/api/auth/refresh` call rotates the token, and `/api/auth/logout` clears `refresh_token_hash` immediately.
- **Timing-Safe Generic Login Errors:** Failed logins always return `401 Unauthorized` with an identical message regardless of whether the email exists.

### 2.2 Authorization & Single-User Data Isolation ("What can you access?")
- **Zero Trust in Client-Supplied IDs:** No request DTO accepts `userId`. The acting user ID is always extracted exclusively from the validated JWT `sub` claim via an `ICurrentUserService` abstraction.
- **Mandatory Ownership Filtering:** Every query and command against `monitors`, `monitor_checks`, `incidents`, and `notification_channels` enforces a `WHERE user_id = @currentUserId` predicate (or joins through `monitor.user_id = @currentUserId`).
- **Anti-Enumeration (`404 Not Found`):** If User B requests `GET /api/monitors/{userAMonitorId}`, `PUT /api/monitors/{userAMonitorId}`, `DELETE /api/monitors/{userAMonitorId}`, or `/checks` / `/incidents` for User A's monitor, the API returns **`404 Not Found`** rather than `403 Forbidden`, preventing attackers from confirming whether arbitrary UUIDs exist.

---

## 3. Defense-in-Depth SSRF Protection Architecture

URL string validation alone is **insufficient** against SSRF because attackers can register public hostnames pointing to `127.0.0.1`, exploit DNS rebinding (switching an IP between validation time and connect time), encode IPs in hexadecimal/octal/IPv4-mapped IPv6 forms, or return `302` redirects pointing to internal addresses.

OpenPulse V2 therefore enforces **five independent layers of SSRF defense**:

```mermaid
flowchart LR
    L1["Layer 1: API Pre-Validation\nScheme (http/https), Port Allowlist,\nHostname & DNS Check"]
    L2["Layer 2: Worker Pre-Flight\nRe-validate URL before each check"]
    L3["Layer 3: SocketsHttpHandler ConnectCallback\nResolve DNS -> Validate EVERY IP\n-> Open Socket to Validated IP"]
    L4["Layer 4: Redirect Guard\nAllowAutoRedirect = false\n(Zero unvalidated hops)"]
    L5["Layer 5: Resource Limits\nStrict Timeout, ResponseHeadersRead,\nZero Body Buffering, Pool Caps"]

    L1 --> L2 --> L3 --> L4 --> L5
```

### Layer 1: Strict URL Scheme, Syntax & Port Policy
- **Allowed Schemes:** Only `http` and `https`. Rejects `file://`, `ftp://`, `gopher://`, `dict://`, `data://`, and malformed URIs.
- **Userinfo Rejection:** Rejects URLs containing embedded credentials (`http://user:pass@host`) to prevent parser confusion attacks.
- **Port Policy:** Default policy restricts outbound checks to standard web ports (`80`, `443`) and optionally configurable safe custom ports (e.g., `8080`, `8443`) while blocking sensitive internal service ports (such as `22` SSH, `25` SMTP, `5432` PostgreSQL, `6379` Redis, `2375` Docker API). Exact allowed ports are configurable via environment policy for self-hosted operators.
- **Hostname Denylist:** Explicitly blocks `localhost`, `*.localhost`, `*.local`, `*.internal`, and single-label internal Docker hostnames (e.g., `postgres`, `api`, `worker`, `metadata.google.internal`).

### Layer 2: Comprehensive IP Blocklist (IPv4 & IPv6)
Every IP literal and every DNS-resolved `IPAddress` is canonicalized (including unwrapping IPv4-mapped IPv6 addresses such as `::ffff:127.0.0.1` via `ip.MapToIPv4()`) and rejected if it falls inside **any** non-public CIDR range:

| Category | IPv4 Ranges Blocked | IPv6 Ranges Blocked | Rationale |
| :--- | :--- | :--- | :--- |
| **Unspecified / "This" Network** | `0.0.0.0/8` | `::/128` | Routes to localhost on Linux/containers |
| **Loopback** | `127.0.0.0/8` | `::1/128` | Blocks host/container loopback services |
| **RFC 1918 Private Networks** | `10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16` | — | Blocks internal LAN & Docker bridge networks |
| **IPv6 Unique Local (ULA)** | — | `fc00::/7` (`fc00::`–`fdff::`) | IPv6 equivalent of RFC 1918 private networks |
| **Link-Local & Cloud Metadata** | `169.254.0.0/16` (includes `169.254.169.254`) | `fe80::/10` | Blocks AWS/GCP/Azure IMDS and link-local hosts |
| **Carrier-Grade NAT (CGNAT)** | `100.64.0.0/10` | — | Blocks Tailscale/shared cloud internal space |
| **Multicast & Broadcast** | `224.0.0.0/4`, `240.0.0.0/4`, `255.255.255.255/32` | `ff00::/8` | Blocks multicast/reserved probing |
| **Documentation / Benchmark** | `192.0.2.0/24`, `198.18.0.0/15`, `198.51.100.0/24`, `203.0.113.0/24` | `2001:db8::/32` | Non-routable test ranges |
| **IPv4-Mapped IPv6** | — | `::ffff:0:0/96` (unwrapped & checked against IPv4 rules) | Prevents IPv6 wrapping bypasses like `http://[::ffff:127.0.0.1]` |

### Layer 3: DNS Rebinding Mitigation (`SocketsHttpHandler.ConnectCallback`)
To eliminate the Time-of-Check-to-Time-of-Use (TOCTOU) window exploited by DNS rebinding:
1. OpenPulse V2 configures a dedicated `SocketsHttpHandler` with a custom `ConnectCallback`.
2. Inside `ConnectCallback(SocketsHttpConnectionContext context, CancellationToken ct)`:
   - Resolves the target hostname **once** via `Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct)`.
   - Validates **every** returned `IPAddress` against the IP Blocklist (if *any* resolved record is private/blocked, the entire connection is aborted with an `SsrfViolationException`).
   - Opens a `Socket` directly to the **validated `IPAddress` and port** (`socket.ConnectAsync(validatedIp, port, ct)`), never re-resolving DNS via the OS stack.
   - Returns the connected `NetworkStream`, allowing .NET's `SslStream` to perform standard TLS handshake and SNI/certificate hostname verification against the original hostname.
3. **Result:** Even if an attacker controls a DNS server with `TTL = 0` that alternates between a public IP and `169.254.169.254`, the socket can physically only connect to a validated public IP.

### Layer 4: Redirect Attack Mitigation
- **v2.0.0 Policy (`AllowAutoRedirect = false`):** Automatic HTTP redirect following is **strictly disabled** on the monitoring `SocketsHttpHandler`.
- If a target returns `301`, `302`, `307`, or `308` (for example, redirecting to `http://127.0.0.1:5432/` or `http://169.254.169.254/latest/meta-data/`), the worker does **not** follow the `Location` header and records the check as `Down` (`is_up = false`, `status_code = 302`).
- **Future Optional Redirect Support (Post-`v2.0.0`):** If opt-in redirect following is ever added later, it must be implemented manually in a loop capped at `MaxRedirects = 3`, passing every hop's `Location` URI through Layers 1–3 before issuing the next request.

### Layer 5: Resource Exhaustion & Network Isolation
- **Strict Per-Request Timeout:** Enforced via linked `CancellationTokenSource` (`default = 10s`, `max = 30s`), covering DNS resolution, TCP connect, TLS handshake, and response headers.
- **Zero Response Body Buffering:** Requests execute with `HttpCompletionOption.ResponseHeadersRead` and dispose the `HttpResponseMessage` immediately after reading the status code (if body reading is ever added post-`v2.0.0`, a hard cap such as `64 KB` must be enforced).
- **Connection Pool Limits:** `SocketsHttpHandler` enforces `MaxConnectionsPerServer = 10`, `PooledConnectionLifetime = TimeSpan.FromMinutes(2)` (so stale DNS/connections rotate cleanly), and `UseCookies = false` (no cross-monitor cookie leakage).
- **Self-Hosted Private Network Opt-In (Documented Tradeoff):** Blocking private IPs is **ON by default**. An explicit, opt-in configuration flag (`Security:AllowPrivateNetworkTargets = false`) is kept `false` by default and requires intentional operator override if a user explicitly wants to monitor internal LAN/Docker services on a trusted private host.

---

## 4. Application & Infrastructure Security Controls

### 4.1 Input Validation
- Every incoming API command is validated by **FluentValidation** before reaching domain logic:
  - Enforces strict string length bounds (`name <= 120`, `url <= 2048`, `email <= 255`, `displayName <= 100`).
  - Enforces exact allowlists (`httpMethod` in `GET`, `HEAD`).
  - Enforces numeric ranges (`intervalSeconds` in `[60, 86400]`, `timeoutSeconds` in `[1, 30]`, `pageSize` in `[1, 100]`).
- ASP.NET Core request body size limit is capped (e.g., `64 KB`) to prevent JSON payload memory exhaustion.

### 4.2 Rate Limiting
ASP.NET Core built-in rate limiting middleware (`System.Threading.RateLimiting`) protects sensitive endpoints with sliding/fixed window limiters partitioned by client IP (or authenticated user ID):

| Policy | Scope | Suggested v2.0.0 Default Limit | Status on Exceed |
| :--- | :--- | :--- | :--- |
| `auth-strict` | `POST /api/auth/login`, `POST /api/auth/register`, `POST /api/auth/refresh` | `10` requests / minute per IP | `429 Too Many Requests` |
| `api-general` | Authenticated `/api/**` endpoints | `120` requests / minute per user | `429 Too Many Requests` |

### 4.3 CORS & HTTP Security Headers
- **CORS:** Explicit origin allowlist configured via `Cors:AllowedOrigins` (no wildcard `*` when `AllowCredentials()` is enabled for HttpOnly refresh cookies).
- **Security Headers:** API and Nginx frontend emit `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: strict-origin-when-cross-origin`, and `Content-Security-Policy` on the SPA.

### 4.4 SQL Injection Prevention
- All database access uses **Entity Framework Core LINQ queries** or **parameterized raw SQL** (`FormattableString` / `NpgsqlParameter` for the worker lease query).
- Zero string concatenation or interpolation into SQL queries is permitted (enforced during code review).

### 4.5 Secret Management
- **Zero Secrets in Git:** Database credentials, JWT signing keys, and environment configs are never committed. Only `.env.example` with non-secret placeholder values is tracked.
- **Startup Fail-Fast:** `OpenPulse.Api` validates at startup that `Jwt:SigningKey` is present and at least 32 bytes (256 bits) long; it refuses to boot with weak or missing secrets in non-test environments.

### 4.6 Safe Logging & Error Handling
- **Sensitive Data Redaction:** Passwords, `Authorization` headers, cookies, JWTs, refresh tokens, and database connection strings are **never** written to logs.
- **Sanitized Check Errors:** Outbound target failure messages stored in `monitor_checks.error_message` are normalized to concise, safe descriptions (e.g., `"Request timed out after 10 seconds."`, `"Blocked by SSRF security policy."`, `"HTTP 503 Service Unavailable"`) capped at 500 characters — never storing raw HTML error pages or internal stack traces.
- **Structured Logging:** Logs use structured fields (`UserId`, `MonitorId`, `TraceId`, `StatusCode`, `ElapsedMs`) for safe observability without log injection.
