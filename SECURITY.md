# Security Policy

Security is a core design priority for **OpenPulse V2** because the platform executes server-side outbound HTTP probes on behalf of authenticated users. We appreciate responsible disclosure from the security community.

---

## Supported Versions

| Version | Supported | Notes |
| :--- | :--- | :--- |
| `2.0.x` | :white_check_mark: Yes | Active stable release line |

---

## Reporting a Vulnerability

**Please do NOT open a public GitHub issue, discussion, or pull request to report a security vulnerability.**

Instead, report vulnerabilities privately through **GitHub Private Vulnerability Reporting (Security Advisories)**:

- https://github.com/SsB-dvlpr/OpenPulse/security/advisories/new

### What to Include in Your Report
To help us triage and remediate issues quickly, please provide:
1. A clear description of the vulnerability and its potential impact.
2. Step-by-step reproduction instructions or a minimal proof of concept (never test against third-party systems you do not own).
3. Affected component(s), version/commit hash, and deployment configuration (Docker Compose vs. local).
4. Any suggested remediation or patch ideas (optional).

### Response Expectations
- **Acknowledgement:** Within **72 hours** of receiving a report.
- **Triage & Assessment:** Within **7 days**, we will confirm severity and reproduction status.
- **Remediation & Disclosure:** We will coordinate a fix, regression test, and patch release (`2.0.x`) before publishing a public security advisory.

---

## High-Priority Security Surface

Reports targeting the following OpenPulse V2 security boundaries are especially valuable:
- **Server-Side Request Forgery (SSRF):** Bypasses of input pre-validation (`SsrfUrlPreValidator`) or connection-time DNS/socket enforcement (`SocketsHttpHandler.ConnectCallback`), including DNS rebinding, IPv4-mapped/NAT64/6to4 IPv6 tricks, port restrictions, or HTTP redirect pivoting.
- **Authentication & Session Security:** JWT Bearer verification flaws, refresh token cookie (`HttpOnly`, `SameSite=Strict`, `Secure`) rotation or revocation bypasses, and password hashing issues.
- **Authorization & Data Isolation (IDOR / BOLA):** Any path allowing one authenticated user to read, modify, pause, resume, or delete another user's monitors, check history, incidents, or dashboard metrics.
- **Abuse & Denial of Service:** Rate limiting (`auth-strict`, `api-general`) bypasses, unbounded response body memory consumption, or worker concurrency exhaustion.

For full architectural details, see [04 — Security Architecture & Threat Model](./docs/04-security-threat-model.md) and [ADR-004: Defense-in-Depth SSRF Protection](./docs/adr/ADR-004-ssrf-defense-in-depth.md).
