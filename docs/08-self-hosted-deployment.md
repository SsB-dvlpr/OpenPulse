# 08 — Self-Hosted Deployment Guide (Docker Compose)

**Project:** OpenPulse V2  
**Deployment Model:** 4-Container Self-Hosted Stack (`postgres`, `api`, `worker`, `frontend`)  
**Related Documents:** [System Architecture](./01-system-architecture.md) · [Security & Threat Model](./04-security-threat-model.md) · [NFR & DevOps](./06-nfr-devops-and-opensource.md)

---

## 1. Architecture Overview

OpenPulse V2 deploys as a self-contained 4-container Docker Compose stack connected through an isolated bridge network (`openpulse-net`):

- **`openpulse-frontend` (Nginx Alpine, non-root):** The **only** container publishing a host port by default (`${OPENPULSE_PORT:-8080}:8080`). Serves the compiled React SPA with client-side fallback (`try_files`) and reverse-proxies `/api/*` and `/health*` directly to `http://api:8080` so browser requests remain same-origin (zero CORS configuration headaches).
- **`openpulse-api` (.NET 10 ASP.NET Core Alpine, non-root):** Internal port `8080` only. Emits structured JSON logs, applies pending EF Core migrations on startup when `DATABASE_APPLY_MIGRATIONS_ON_STARTUP=true`, validates production secrets fail-fast, and exposes `/health`, `/health/ready`, and `/health/live`.
- **`openpulse-worker` (.NET 10 Runtime Alpine, non-root):** No inbound ports. Starts only after `api` reports `healthy` (ensuring database schema migrations are already applied), runs scheduled HTTP checks with `SocketsHttpHandler.ConnectCallback` SSRF protection, and evaluates the 3-failure incident lifecycle.
- **`openpulse-postgres` (PostgreSQL 17 Alpine):** Internal port `5432` only (never exposed to the public internet in production mode) with persistent named volume `openpulse_pgdata`.

---

## 2. Prerequisites

- **Docker Engine** `24+` (or Docker Desktop on Windows/macOS)
- **Docker Compose v2** (`docker compose version`)
- No `.NET SDK` or `Node.js` installation is required on the target server.

---

## 3. Quick Deployment Steps

### Step 1: Clone the Repository
```bash
git clone https://github.com/SsB-dvlpr/OpenPulse.git
cd OpenPulse
```

### Step 2: Create `.env` from Template
```bash
cp .env.example .env
```
*(Windows PowerShell: `Copy-Item .env.example .env`)*

### Step 3: Generate Strong Production Secrets
OpenPulse V2 enforces **fail-fast startup validation** in `Production`: both `OpenPulse.Api` and `OpenPulse.Worker` will refuse to start if `POSTGRES_PASSWORD` or `Jwt__SigningKey` is missing, shorter than 32 bytes, or left as an example placeholder (`change_me...` / `replace_with_...`).

Generate cryptographically strong secrets:

**Linux / macOS (OpenSSL):**
```bash
# Strong PostgreSQL password
openssl rand -hex 24

# Strong JWT HS256 signing key (>= 32 bytes)
openssl rand -base64 48
```

**Windows PowerShell:**
```powershell
# Strong PostgreSQL password (48 hex chars)
$b = New-Object byte[] 24; [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); ([BitConverter]::ToString($b) -replace '-', '').ToLowerInvariant()

# Strong JWT signing key (64 base64 chars)
$k = New-Object byte[] 48; [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($k); [Convert]::ToBase64String($k)
```

Edit `.env` and set at minimum:
```dotenv
OPENPULSE_PORT=8080
POSTGRES_PASSWORD=<your-generated-postgres-password>
Jwt__SigningKey=<your-generated-jwt-signing-key>
CORS_ALLOWED_ORIGINS=http://localhost:8080
```
*(When serving under a public HTTPS domain such as `https://status.example.com`, set `CORS_ALLOWED_ORIGINS=https://status.example.com` and `Auth__RequireHttpsCookie=true`.)*

### Step 4: Build & Launch the Full Stack
```bash
docker compose up -d --build
```

### Step 5: Verify Service Health
```bash
docker compose ps
curl -fsS http://localhost:8080/health
```
Open **`http://localhost:8080`** in your browser to register your account and start adding HTTP monitors.

---

## 4. Putting TLS / HTTPS in Front (Production Domains)

In production internet deployments, terminate TLS with a reverse proxy such as **Caddy**, **Traefik**, or host **Nginx** forwarding traffic to `127.0.0.1:8080` and setting `X-Forwarded-For` and `X-Forwarded-Proto: https`.

Example minimal **Caddyfile** (automatic Let's Encrypt HTTPS):
```caddyfile
monitor.example.com {
    reverse_proxy 127.0.0.1:8080
}
```

`OpenPulse.Api` enables ASP.NET Core `ForwardedHeadersMiddleware`, so:
- `X-Forwarded-Proto: https` automatically marks refresh cookies as `Secure`.
- `X-Forwarded-For` preserves real client IP addresses for `auth-strict` rate limiting.
- Set `Auth__RequireHttpsCookie=true` in `.env` for HTTPS-only deployments.

---

## 5. Operations: Logs, Backups & Upgrades

### Inspecting Structured JSON Logs
All containers use Docker `json-file` log rotation (`max-size: 10m`, `max-file: 3`) to prevent unbounded disk growth:
```bash
docker compose logs -f api worker
docker compose logs --tail=100 frontend
```

### PostgreSQL Backup & Restore
Create a compressed SQL dump without stopping OpenPulse:
```bash
docker compose exec -T postgres pg_dump -U "${POSTGRES_USER:-openpulse}" -d "${POSTGRES_DB:-openpulse}" > openpulse-backup-$(date +%F).sql
```

Restore from a SQL backup (stop `api` and `worker` first to avoid concurrent writes):
```bash
docker compose stop api worker
docker compose exec -T postgres psql -U "${POSTGRES_USER:-openpulse}" -d "${POSTGRES_DB:-openpulse}" < openpulse-backup-YYYY-MM-DD.sql
docker compose start api worker
```

### Safe Upgrades
```bash
git pull origin main
docker compose up -d --build
docker compose ps
```
Pending EF Core schema migrations are applied automatically by `openpulse-api` before `openpulse-worker` starts.

---

## 6. Local Host Development Mode (Optional Override)

When developing locally with `dotnet run` and `npm run dev` on the host machine, start only PostgreSQL with host port publishing via `docker-compose.dev.yml`:
```bash
docker compose -f docker-compose.yml -f docker-compose.dev.yml up -d postgres
```
This publishes PostgreSQL on `localhost:5433` while keeping `docker-compose.yml` hardened by default for self-hosted production servers.
