# Contributing to OpenPulse V2

Thank you for your interest in contributing to **OpenPulse V2**! OpenPulse is an open-source, self-hosted API monitoring platform built with `.NET 10`, `PostgreSQL`, and `React + TypeScript`. Every well-crafted bug report, documentation improvement, security test, and pull request helps make self-hosted monitoring simpler and safer for everyone.

By participating in this project, you agree to abide by our [Code of Conduct](./CODE_OF_CONDUCT.md).

---

## 1. Before You Start

- **Security vulnerabilities:** Please do **not** open a public issue or pull request for security vulnerabilities. Follow the private disclosure process in [SECURITY.md](./SECURITY.md).
- **Large changes:** Before implementing a major new feature (for example, `v2.1` notification channel providers), open a Feature Request issue first so we can align on architecture and keep changes aligned with existing [Architecture Decision Records (ADRs)](./docs/adr/ADR-001-modular-monolith-with-separate-worker.md).
- **Explore the docs:** Review [System Architecture](./docs/01-system-architecture.md) and [Security & Threat Model](./docs/04-security-threat-model.md) to understand our layer boundaries and security invariants.

---

## 2. Local Development Setup

### Prerequisites
- `.NET 10` SDK (`dotnet --version`)
- `Node.js 24 LTS` and `npm` (`node -v`)
- `Docker Engine` + `Docker Compose v2` (required for PostgreSQL and Testcontainers integration tests)

### Setup Steps
```bash
# 1. Fork and clone the repository
git clone https://github.com/<your-username>/OpenPulse.git
cd OpenPulse

# 2. Configure local environment variables (.env is gitignored)
cp .env.example .env
cp frontend/.env.example frontend/.env

# 3. Start PostgreSQL on localhost:5433 using the local dev override
docker compose -f docker-compose.yml -f docker-compose.dev.yml up -d postgres

# 4. Apply EF Core migrations
dotnet ef database update --project src/OpenPulse.Infrastructure --startup-project src/OpenPulse.Api

# 5. Build and run all backend tests (Unit + Testcontainers Integration/Security/Performance)
dotnet build OpenPulse.sln
dotnet test OpenPulse.sln

# 6. Install frontend dependencies and run checks
cd frontend
npm ci
npm run type-check
npm run lint
npm test
npm run build
```

---

## 3. Branching & Commit Conventions

### Branch Naming
Create short-lived topic branches from an up-to-date `main` branch:
- `feat/<short-description>` — new capability (e.g., `feat/webhook-notifier`)
- `fix/<short-description>` — bug fix (e.g., `fix/monitor-filter-reset`)
- `security/<short-description>` — security hardening or regression tests
- `docs/<short-description>` — documentation updates
- `test/<short-description>` — test additions or refactors

### Conventional Commits
Use [Conventional Commits](https://www.conventionalcommits.org/) for clear, scannable history:
- `feat(scope): add ...`
- `fix(scope): resolve ...`
- `security(scope): harden ...`
- `test(scope): add tests for ...`
- `docs(scope): update ...`
- `chore(scope): maintain ...`
- `ci(scope): update workflow ...`

---

## 4. Engineering & Security Standards

### Backend (`.NET 10` / C#)
- **Respect Modular Monolith boundaries:** `OpenPulse.Domain` must stay 100% dependency-free. `OpenPulse.Application` references only `OpenPulse.Domain`. Keep EF Core and infrastructure details inside `OpenPulse.Infrastructure`.
- **Avoid over-abstraction:** Follow SOLID principles pragmatically — do not introduce unnecessary generic repository wrappers (`IRepository<T>`) or speculative layers.
- **Rich Domain Model:** Keep business invariants (check interval bounds, timeout limits, 3-failure incident threshold, auto-resolve rules) encapsulated in Domain entities rather than scattered across endpoints.
- **Strict Tenant/User Isolation:** Every query or command touching `Monitors`, `MonitorChecks`, `Incidents`, or `NotificationChannels` must filter by the authenticated `UserId` from `ICurrentUserService` and return `404 Not Found` on unauthorized cross-user access.
- **SSRF Safety:** Never bypass `SsrfUrlPreValidator` or `SsrfProtectedSocketsHandlerFactory` (`ConnectCallback`, `AllowAutoRedirect = false`, `HttpCompletionOption.ResponseHeadersRead`).
- **Safe Logging:** Never log passwords, JWTs, refresh tokens, `Authorization` headers, or database connection strings.
- **Zero Warnings:** Ensure `dotnet build OpenPulse.sln --configuration Release` completes with zero compiler warnings.

### Frontend (`React + TypeScript + Tailwind CSS`)
- **Strict TypeScript:** Avoid `any`; mirror backend DTOs accurately in `frontend/src/types/api.ts`.
- **Lean State Management:** Use React Context for global app state (Auth/Theme/Preferences) and TanStack Query for server state — do not add heavy global state libraries without architectural consensus.
- **Complete UI States:** Always handle loading (skeleton), empty (`—` instead of `NaN`/`null%`), and RFC 7807 `ProblemDetails` error states.
- **Accessibility:** Pair status colors with icons and clear labels; bind `<label htmlFor>` to inputs.

---

## 5. Testing Requirements

Before opening a Pull Request, verify all automated checks pass locally:

```bash
# Backend Release build + all Unit, Integration, Worker, Security & Performance tests
dotnet build OpenPulse.sln --configuration Release
dotnet test OpenPulse.sln --configuration Release

# Frontend TypeScript, lint, Vitest, and production bundle
cd frontend
npm run type-check
npm run lint
npm test
npm run build
```

New features and bug fixes must include corresponding automated tests:
- Pure domain/validation/SSRF rules -> `tests/OpenPulse.UnitTests`
- API endpoints, EF Core constraints, Worker loops, IDOR/SSRF security -> `tests/OpenPulse.IntegrationTests` (backed by real Testcontainers PostgreSQL)
- Frontend utilities, forms, guards, empty states -> `frontend/src/test/`

---

## 6. Pull Request Process

1. Rebase or merge the latest `main` into your branch and resolve any conflicts cleanly.
2. Fill out the Pull Request template completely, linking any relevant issue.
3. Keep PRs focused and reasonably sized so reviews are fast and thorough.
4. Wait for all **OpenPulse V2 CI** checks (`backend-ci`, `frontend-ci`, `docker-build-verify`) to turn green.
5. Address reviewer feedback constructively; once approved, maintainers will merge your PR into `main`.

Thank you for helping improve OpenPulse V2!
