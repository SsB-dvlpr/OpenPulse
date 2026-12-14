# ADR-004: Defense-in-Depth SSRF Protection Architecture

**Status:** Accepted  
**Date:** 2026-12-14  
**Related Documents:** [Security & Threat Model](../04-security-threat-model.md) · [System Architecture](../01-system-architecture.md) · [Testing Strategy](../05-testing-strategy.md)

---

## Decision Title
Enforce multi-layered SSRF protection culminating in a custom `SocketsHttpHandler.ConnectCallback` that resolves DNS, validates every resolved IPv4/IPv6 address against a strict non-public blocklist, connects directly to the validated IP, and disables automatic HTTP redirects (`AllowAutoRedirect = false`).

---

## Context
OpenPulse V2 accepts user-provided URLs and performs automated outbound HTTP `GET`/`HEAD` requests from the server (`OpenPulse.Worker`). In containerized and cloud self-hosted environments (Docker Compose, AWS EC2, GCP Compute Engine, Azure VMs, DigitalOcean), an unprotected server-side HTTP client allows attackers to scan internal Docker containers (`postgres:5432`), probe `localhost` admin panels, or exfiltrate cloud instance credentials from metadata services (`169.254.169.254`).

---

## Problem
URL validation at the API controller level (`Uri.TryCreate` + checking string for `"localhost"`) is easily bypassed via:
1. Public domains whose DNS A/AAAA records resolve to `127.0.0.1` or `169.254.169.254`.
2. **DNS Rebinding** (TOCTOU): a malicious DNS server with `TTL = 0` returns a public IP during API validation, then returns `169.254.169.254` milliseconds later when `HttpClient` opens the TCP socket.
3. **HTTP Redirects:** a public URL returns `302 Found` with `Location: http://127.0.0.1:8080/admin`.
4. **IP Representation Tricks:** IPv4-mapped IPv6 (`http://[::ffff:127.0.0.1]/`), decimal/octal IP encoding, or `0.0.0.0`.

How do we close all of these attack vectors reliably in `.NET 10`?

---

## Considered Alternatives

### 1. API-Only Regex / Hostname Blacklist
- **Pros:** Simple to write.
- **Cons:** Completely vulnerable to custom DNS records, DNS rebinding, IPv6-mapped IPv4, and HTTP redirects. Unacceptable security posture.

### 2. Dedicated Outbound Egress Proxy (e.g., Squid / Envoy Sidecar)
- **Pros:** Network-layer enforcement independent of application code.
- **Cons:** Adds another infrastructure container and complex proxy configuration to every self-hosted deployment; harder for developers to test locally in unit/integration tests.

### 3. Defense-in-Depth in `.NET` (`FluentValidation` Pre-Check + `SocketsHttpHandler.ConnectCallback` + `AllowAutoRedirect = false`) (Chosen)
- **Pros:** Eliminates the DNS rebinding TOCTOU gap completely because DNS resolution, IP validation, and `Socket.ConnectAsync(validatedIp, port)` execute atomically inside `ConnectCallback`. Preserves native TLS/SNI certificate hostname validation because .NET still passes the original hostname to `SslStream`. Zero extra containers required, and fully verifiable via unit and integration tests.
- **Cons:** Requires careful implementation of CIDR matching for both IPv4 and IPv6 (including `ip.MapToIPv4()` unwrapping) and explicit handling for users who intentionally want to monitor private LAN hosts.

---

## Decision
OpenPulse V2 will enforce five-layer SSRF defense:
1. **API Pre-Validation:** Reject non-`http`/`https` schemes, embedded credentials, disallowed ports, internal hostnames, and DNS resolutions containing blocked IPs immediately at monitor creation/update (`400 Bad Request`).
2. **Socket-Layer Guard (`SocketsHttpHandler.ConnectCallback`):** On every outbound connection in `OpenPulse.Worker`, resolve DNS once, validate **every** returned `IPAddress` (unwrapping IPv4-mapped IPv6) against the full non-public blocklist (`0.0.0.0/8`, `127.0.0.0/8`, `10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16`, `169.254.0.0/16`, `100.64.0.0/10`, `224.0.0.0/4+`, `::/128`, `::1`, `fc00::/7`, `fe80::/10`, `ff00::/8`), and open the TCP socket directly to the validated IP.
3. **No Auto-Redirects (`AllowAutoRedirect = false`):** Prevent `3xx` redirect SSRF pivots entirely in `v2.0.0`.
4. **Resource Exhaustion Caps:** Enforce strict `CancellationToken` timeouts (`10s` default, `30s` max), `HttpCompletionOption.ResponseHeadersRead` (zero body buffering), `UseCookies = false`, and `MaxConnectionsPerServer = 10`.
5. **Secure Default with Explicit Opt-In:** Private IP blocking is enabled by default (`Security:AllowPrivateNetworkTargets = false`).

---

## Consequences

### Positive
- Protects self-hosted OpenPulse V2 instances against DNS rebinding, redirect SSRF, IPv6-mapped bypasses, and cloud metadata theft out of the box.
- Keeps Docker Compose deployment lean with no mandatory proxy sidecar.
- Every CIDR rule and attack vector is covered by automated unit and security tests in CI.

### Negative & Mitigations
- **Endpoints returning `301`/`302` are marked `Down` in `v2.0.0`:** Clearly documented in PRD and UI helper text instructing users to monitor the canonical final endpoint URL.
- **Self-hosted users monitoring private LAN APIs are blocked by default:** Mitigated by documenting the explicit `Security:AllowPrivateNetworkTargets` opt-in setting and its security implications for trusted private networks.
