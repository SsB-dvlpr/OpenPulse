# 03 — API Specification

**Project:** OpenPulse V2  
**Base Path:** `/api`  
**Content Type:** `application/json` (Error responses: `application/problem+json`)  
**Status:** Stage 1 — Architecture & Design  
**Related Documents:** [PRD & MVP Scope](./00-prd-and-mvp-scope.md) · [Database Design](./02-database-design.md) · [Security & Threat Model](./04-security-threat-model.md)

---

## 1. API Conventions

- **JSON Casing:** `camelCase` for all request and response JSON properties.
- **Timestamps:** ISO-8601 UTC format (e.g., `"2026-12-14T15:30:00Z"`).
- **Authentication:** All endpoints except `/api/auth/register`, `/api/auth/login`, `/api/auth/refresh`, `/health/live`, and `/health/ready` require an `Authorization: Bearer <accessToken>` header.
- **Refresh Token Delivery:** Delivered and read via an `HttpOnly`, `Secure` (in HTTPS/production), `SameSite=Strict` cookie (`openpulse_refresh_token`) scoped to `/api/auth`.
- **Pagination Convention:** All collection endpoints accept `page` (default `1`, min `1`) and `pageSize` (default `20`, min `1`, max `100`) and return a consistent envelope:

```json
{
  "items": [],
  "page": 1,
  "pageSize": 20,
  "totalCount": 42,
  "totalPages": 3
}
```

- **Standardized Error Format (RFC 7807 `ProblemDetails`):** All `4xx` and `5xx` errors return `Content-Type: application/problem+json` without leaking stack traces or internal exception details:

```json
{
  "type": "https://openpulse.dev/errors/validation-failed",
  "title": "One or more validation errors occurred.",
  "status": 400,
  "instance": "/api/monitors",
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01",
  "errors": {
    "intervalSeconds": ["Check interval must be at least 60 seconds."],
    "httpMethod": ["Only GET and HEAD HTTP methods are supported."]
  }
}
```

---

## 2. Authentication Endpoints (`/api/auth`)

### `POST /api/auth/register`
Creates a new user account.

- **Auth:** Public (Rate-limited)
- **Request Body:**
```json
{
  "email": "developer@example.com",
  "displayName": "Ada Lovelace",
  "password": "StrongPassword!123"
}
```
- **Responses:**
  - `201 Created` (sets `openpulse_refresh_token` HttpOnly cookie):
  ```json
  {
    "accessToken": "eyJhbGciOiJIUzI1NiIs...",
    "expiresInSeconds": 900,
    "user": {
      "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
      "email": "developer@example.com",
      "displayName": "Ada Lovelace",
      "createdAt": "2026-12-14T15:00:00Z"
    }
  }
  ```
  - `400 Bad Request` — Invalid email format, missing display name, or weak password.
  - `409 Conflict` — Email address already registered.
  - `429 Too Many Requests` — Rate limit exceeded.

---

### `POST /api/auth/login`
Authenticates an existing user and issues an access token plus rotated refresh token cookie.

- **Auth:** Public (Rate-limited)
- **Request Body:**
```json
{
  "email": "developer@example.com",
  "password": "StrongPassword!123"
}
```
- **Responses:**
  - `200 OK` (same response shape as `register`, sets `openpulse_refresh_token` HttpOnly cookie).
  - `400 Bad Request` — Malformed request payload.
  - `401 Unauthorized` — Invalid email or password (generic error message to prevent account enumeration).
  - `429 Too Many Requests` — Rate limit exceeded.

---

### `POST /api/auth/refresh`
Rotates the HttpOnly refresh token cookie and returns a fresh short-lived JWT access token.

- **Auth:** Requires valid `openpulse_refresh_token` cookie.
- **Responses:**
  - `200 OK` — Returns new `accessToken`, `expiresInSeconds`, and `user`, and sets a new rotated refresh token cookie.
  - `401 Unauthorized` — Missing, expired, or revoked refresh token.

---

### `POST /api/auth/logout`
Revokes the user's stored `refresh_token_hash` in PostgreSQL and expires the `openpulse_refresh_token` cookie.

- **Auth:** Required (`Bearer` token)
- **Responses:**
  - `204 No Content`
  - `401 Unauthorized`

---

### `GET /api/auth/me`
Returns the authenticated user's profile.

- **Auth:** Required (`Bearer` token)
- **Responses:**
  - `200 OK`:
  ```json
  {
    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
    "email": "developer@example.com",
    "displayName": "Ada Lovelace",
    "createdAt": "2026-12-14T15:00:00Z"
  }
  ```
  - `401 Unauthorized`

---

## 3. Monitor Endpoints (`/api/monitors`)

All monitor endpoints enforce strict ownership (`monitor.user_id == currentUser.id`). Accessing another user's monitor ID returns `404 Not Found`.

### `GET /api/monitors`
Lists monitors owned by the authenticated user.

- **Auth:** Required
- **Query Parameters:**
  - `page` (`int`, default `1`)
  - `pageSize` (`int`, default `20`, max `100`)
  - `status` (`Pending | Up | Down | Paused`, optional)
  - `isActive` (`true | false`, optional)
  - `search` (`string`, optional — case-insensitive substring match on `name` or `url`)
- **Responses:**
  - `200 OK`:
  ```json
  {
    "items": [
      {
        "id": "8c2d5c1e-7a4b-4b2a-9e0a-1b2c3d4e5f60",
        "name": "Payments API Health",
        "url": "https://api.example.com/health",
        "httpMethod": "GET",
        "intervalSeconds": 60,
        "timeoutSeconds": 10,
        "status": "Up",
        "isActive": true,
        "consecutiveFailures": 0,
        "lastCheckedAt": "2026-12-14T15:29:00Z",
        "nextCheckAt": "2026-12-14T15:30:00Z",
        "createdAt": "2026-12-10T09:00:00Z",
        "updatedAt": "2026-12-14T15:29:00Z"
      }
    ],
    "page": 1,
    "pageSize": 20,
    "totalCount": 1,
    "totalPages": 1
  }
  ```
  - `401 Unauthorized`

---

### `POST /api/monitors`
Creates a new HTTP monitor after FluentValidation and SSRF pre-validation.

- **Auth:** Required
- **Request Body:**
```json
{
  "name": "Payments API Health",
  "url": "https://api.example.com/health",
  "httpMethod": "GET",
  "intervalSeconds": 60,
  "timeoutSeconds": 10
}
```
- **Validation Rules:**
  - `name`: required, 1–120 characters.
  - `url`: required, valid absolute `http://` or `https://` URI, max 2048 characters, must pass SSRF validator (no localhost, loopback, private IP, link-local, or cloud metadata hosts).
  - `httpMethod`: required, must be `"GET"` or `"HEAD"`.
  - `intervalSeconds`: required, integer between `60` and `86400`.
  - `timeoutSeconds`: optional (defaults to `10`), integer between `1` and `30`.
- **Responses:**
  - `201 Created` (with `Location: /api/monitors/{id}` header and created monitor JSON body).
  - `400 Bad Request` — Validation or SSRF policy failure.
  - `401 Unauthorized`

---

### `GET /api/monitors/{id}`
Retrieves a single monitor by UUID, including 24-hour summary stats for its detail view.

- **Auth:** Required
- **Responses:**
  - `200 OK`:
  ```json
  {
    "id": "8c2d5c1e-7a4b-4b2a-9e0a-1b2c3d4e5f60",
    "name": "Payments API Health",
    "url": "https://api.example.com/health",
    "httpMethod": "GET",
    "intervalSeconds": 60,
    "timeoutSeconds": 10,
    "status": "Up",
    "isActive": true,
    "consecutiveFailures": 0,
    "lastCheckedAt": "2026-12-14T15:29:00Z",
    "nextCheckAt": "2026-12-14T15:30:00Z",
    "uptime24hPercent": 99.86,
    "averageResponseTime24hMs": 142,
    "hasOpenIncident": false,
    "createdAt": "2026-12-10T09:00:00Z",
    "updatedAt": "2026-12-14T15:29:00Z"
  }
  ```
  - `401 Unauthorized`
  - `404 Not Found` — Monitor does not exist or belongs to another user.

---

### `PUT /api/monitors/{id}`
Updates an existing monitor's configuration. Re-validates all fields including SSRF URL checks.

- **Auth:** Required
- **Request Body:** Same schema as `POST /api/monitors`.
- **Responses:**
  - `200 OK` — Returns updated monitor object.
  - `400 Bad Request` — Validation or SSRF policy failure.
  - `401 Unauthorized`
  - `404 Not Found`

---

### `DELETE /api/monitors/{id}`
Deletes a monitor and cascades deletion to its `monitor_checks` and `incidents`.

- **Auth:** Required
- **Responses:**
  - `204 No Content`
  - `401 Unauthorized`
  - `404 Not Found`

---

### `POST /api/monitors/{id}/pause`
Pauses an active monitor (`isActive = false`, `status = 'Paused'`). Idempotent if already paused.

- **Auth:** Required
- **Responses:**
  - `200 OK` — Returns updated monitor object (`status: "Paused"`, `isActive: false`).
  - `401 Unauthorized`
  - `404 Not Found`

---

### `POST /api/monitors/{id}/resume`
Resumes a paused monitor (`isActive = true`, `status = 'Pending'`, `nextCheckAt = NOW()`). Idempotent if already active.

- **Auth:** Required
- **Responses:**
  - `200 OK` — Returns updated monitor object (`isActive: true`).
  - `401 Unauthorized`
  - `404 Not Found`

---

## 4. Monitor Checks & History Endpoints

### `GET /api/monitors/{id}/checks`
Returns paginated check execution history for a specific monitor ordered by `checkedAt DESC`.

- **Auth:** Required (verifies monitor ownership first)
- **Query Parameters:**
  - `page` (`int`, default `1`)
  - `pageSize` (`int`, default `20`, max `100`)
  - `from` (`ISO-8601 UTC datetime`, optional)
  - `to` (`ISO-8601 UTC datetime`, optional)
  - `isUp` (`true | false`, optional)
- **Responses:**
  - `200 OK`:
  ```json
  {
    "items": [
      {
        "id": 10582,
        "monitorId": "8c2d5c1e-7a4b-4b2a-9e0a-1b2c3d4e5f60",
        "isUp": true,
        "statusCode": 200,
        "responseTimeMs": 128,
        "errorMessage": null,
        "checkedAt": "2026-12-14T15:29:00Z"
      },
      {
        "id": 10581,
        "monitorId": "8c2d5c1e-7a4b-4b2a-9e0a-1b2c3d4e5f60",
        "isUp": false,
        "statusCode": null,
        "responseTimeMs": 10002,
        "errorMessage": "Request timed out after 10 seconds.",
        "checkedAt": "2026-12-14T15:28:00Z"
      }
    ],
    "page": 1,
    "pageSize": 20,
    "totalCount": 1440,
    "totalPages": 72
  }
  ```
  - `400 Bad Request` — Invalid date range (`from > to`).
  - `401 Unauthorized`
  - `404 Not Found`

---

## 5. Incident Endpoints

### `GET /api/incidents`
Lists incidents across all monitors owned by the authenticated user, ordered by `startedAt DESC`.

- **Auth:** Required
- **Query Parameters:**
  - `page` (`int`, default `1`)
  - `pageSize` (`int`, default `20`, max `100`)
  - `status` (`Open | Resolved`, optional)
  - `monitorId` (`UUID`, optional)
- **Responses:**
  - `200 OK`:
  ```json
  {
    "items": [
      {
        "id": "9f1a2b3c-4d5e-6f70-8192-a3b4c5d6e7f8",
        "monitorId": "8c2d5c1e-7a4b-4b2a-9e0a-1b2c3d4e5f60",
        "monitorName": "Payments API Health",
        "status": "Resolved",
        "startedAt": "2026-12-14T12:03:00Z",
        "resolvedAt": "2026-12-14T12:08:00Z",
        "durationSeconds": 300,
        "failureCount": 5,
        "initialError": "HTTP 503 Service Unavailable"
      }
    ],
    "page": 1,
    "pageSize": 20,
    "totalCount": 1,
    "totalPages": 1
  }
  ```
  - `401 Unauthorized`

---

### `GET /api/monitors/{id}/incidents`
Lists incidents for a specific monitor owned by the authenticated user, ordered by `startedAt DESC`.

- **Auth:** Required
- **Query Parameters:** `page`, `pageSize`, `status` (`Open | Resolved`, optional).
- **Responses:**
  - `200 OK` (same paginated incident schema as `GET /api/incidents`).
  - `401 Unauthorized`
  - `404 Not Found`

---

## 6. Dashboard Summary Endpoint

### `GET /api/dashboard/summary`
Returns an aggregated operational snapshot across all monitors owned by the authenticated user.

- **Auth:** Required
- **Responses:**
  - `200 OK`:
  ```json
  {
    "totalMonitors": 8,
    "upCount": 6,
    "downCount": 1,
    "pausedCount": 1,
    "pendingCount": 0,
    "activeIncidentsCount": 1,
    "uptime24hPercent": 99.42,
    "averageResponseTime24hMs": 165,
    "recentIncidents": [
      {
        "id": "9f1a2b3c-4d5e-6f70-8192-a3b4c5d6e7f8",
        "monitorId": "8c2d5c1e-7a4b-4b2a-9e0a-1b2c3d4e5f60",
        "monitorName": "Payments API Health",
        "status": "Open",
        "startedAt": "2026-12-14T15:20:00Z",
        "resolvedAt": null,
        "durationSeconds": null,
        "failureCount": 4,
        "initialError": "HTTP 502 Bad Gateway"
      }
    ]
  }
  ```
  - `401 Unauthorized`

---

## 7. Operational Health Endpoints

Used by Docker Compose healthchecks and container orchestrators (unauthenticated, expose zero business data):

| Endpoint | Purpose | Success Response | Failure Response |
| :--- | :--- | :--- | :--- |
| `GET /health/live` | Process liveness check | `200 OK` (`{"status":"Healthy"}`) | `503 Service Unavailable` |
| `GET /health/ready` | Readiness check verifying PostgreSQL connectivity | `200 OK` (`{"status":"Healthy"}`) | `503 Service Unavailable` |

---

## 8. HTTP Status Code Summary

| Status Code | Meaning in OpenPulse V2 |
| :--- | :--- |
| `200 OK` | Request succeeded with response body. |
| `201 Created` | Resource created (`register`, `create monitor`). |
| `204 No Content` | Action succeeded with empty body (`logout`, `delete monitor`). |
| `400 Bad Request` | FluentValidation error, invalid query params, or SSRF URL rejection. |
| `401 Unauthorized` | Missing, malformed, expired, or invalid JWT / credentials. |
| `404 Not Found` | Resource does not exist **or** belongs to a different user (prevents IDOR existence leaks). |
| `409 Conflict` | Uniqueness conflict (e.g., duplicate email on registration). |
| `429 Too Many Requests` | Rate limiter threshold exceeded (includes `Retry-After` header). |
| `500 Internal Server Error` | Unhandled server exception (logged internally with `traceId`; generic RFC 7807 response returned). |
