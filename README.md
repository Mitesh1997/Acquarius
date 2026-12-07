# Support Ticket Tracker

A full-stack **Support Ticket Tracker** built for the Senior Full Stack Engineer Technical Assessment using **ASP.NET Core Web API (.NET 10)**, **ASP.NET Core Identity + JWT Authentication**, **Entity Framework Core**, **SQL Server**, **xUnit**, and **React + TypeScript**.

Part 2 code reviews and the optional Bonus AI/LLM design answer are in [REVIEW.md](./REVIEW.md).

---

## Architecture Overview

```mermaid
flowchart LR
    UI["React + TypeScript SPA (In-Memory Access Token)"] -->|"Bearer JWT + HttpOnly Refresh Cookie (/api/*)"| API["ASP.NET Core Web API (Rate Limiter, Security Headers, HTTPS/HSTS)"]
    API -->|"Controller -> AuthService / AdminService / TicketService"| SVC["Identity + RBAC + Parameterized EF Core"]
    SVC -->|"Least-Privilege SQL User"| DB[("SQL Server (Tickets, Identity, RefreshTokens)")]
```

### Repository Structure

```text
.
├── .github/workflows/ci.yml              # CI pipeline: backend build/tests + frontend typecheck/lint/tests/build
├── .env.example                          # Template environment variables for Docker Compose
├── backend/
│   ├── TicketTracker.sln
│   ├── database/
│   │   └── least-privilege-setup.sql     # Least-privilege SQL Server runtime login & DML grants
│   ├── src/TicketTracker.Api/
│   │   ├── Controllers/                  # AuthController, TicketsController, AdminController
│   │   ├── Data/                         # IdentityDbContext, Fluent API config, EF Core migrations, Seeder
│   │   ├── Domain/                       # Ticket, ApplicationUser, RefreshToken, AppRoles
│   │   ├── DTOs/                         # Request/response DTOs (no entities exposed; prevents mass assignment)
│   │   ├── Middleware/                   # GlobalExceptionHandler & SecurityHeadersMiddleware
│   │   ├── Security/                     # JwtOptions & InputSanitizer
│   │   ├── Serialization/                # Snake-case enum model binding
│   │   ├── Services/                     # AuthService, TokenService, AdminService, TicketService
│   │   ├── Dockerfile
│   │   └── Program.cs
│   └── tests/TicketTracker.Tests/        # xUnit unit + integration + security/RBAC tests
├── frontend/
│   ├── src/
│   │   ├── api/                          # In-memory token store, 401 refresh-retry client, ProblemDetails parser
│   │   ├── auth/                         # AuthContext (silent cookie session hydration, role helpers)
│   │   ├── components/                   # ProtectedRoute, SummaryPanel, TicketForm, TicketFilters, TicketList, Modals
│   │   ├── hooks/                        # useDebounce hook
│   │   ├── pages/                        # TicketBoardPage, NewTicketPage, LoginPage, RegisterPage, AdminPage, UnauthorizedPage
│   │   ├── styles/                       # Responsive desktop/mobile CSS
│   │   ├── test/                         # Vitest + React Testing Library specs
│   │   └── types/                        # Strict TypeScript models (no `any`)
│   ├── Dockerfile
│   └── nginx.conf
├── docker-compose.yml                    # SQL Server 2022 + API + Nginx Frontend
├── README.md
└── REVIEW.md                             # Part 2 C# & SQL reviews + Bonus AI/LLM answer
```

---

## Security & Authentication Highlights

- **ASP.NET Core Identity & Password Hashing:** PBKDF2 password hashing via `UserManager<ApplicationUser>`, strong password rules (min 8 chars, upper, lower, digit, symbol), and account lockout (5 failed logins -> 10 min lockout).
- **Short-Lived JWT Access Tokens & Refresh Token Rotation:**
  - Access tokens expire in **15 minutes** (`Jwt:AccessTokenMinutes`).
  - Refresh tokens are 64-byte CSPRNG values stored only as **SHA-256 hashes** (`RefreshTokens.TokenHash`) and delivered in `HttpOnly`, `SameSite=Strict`, path-scoped (`/api/auth`) cookies.
  - Every `POST /api/auth/refresh` rotates the refresh token and marks the previous token revoked; replaying an already-revoked token triggers **reuse detection**, revoking the entire token family.
- **Role-Based Authorization (`Admin`, `Agent`):**
  - Registration (`POST /api/auth/register`) is restricted to **Admin** users (`[Authorize(Roles = "Admin")]`); initial Admin bootstrap uses `SeedAdmin` configuration outside source code.
  - Viewing, searching, summarizing, creating, updating, changing status, and deleting tickets all require an authenticated `Agent` or `Admin`.
  - Administrative operations (`GET /api/admin/users`, `PUT /api/admin/users/{id}/role`, `DELETE /api/admin/tickets/closed`, and user registration) require `Admin`.
- **API & Infrastructure Hardening:**
  - Fixed-window rate limiting (`429 Too Many Requests` + `Retry-After`) on auth (`10/min`) and write (`60/min`) endpoints.
  - Security headers (`X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy`, `Permissions-Policy`), strict CORS with `AllowCredentials()`, `UseHsts()` + `UseHttpsRedirection()` in production, `InputSanitizer`, and zero PII/token/password logging (`Microsoft.EntityFrameworkCore.Database.Command: Warning`).
  - Connection strings and JWT signing keys are **never committed in source code**—provide them via `dotnet user-secrets` or environment variables.
- **Frontend Auth UX:**
  - Access tokens remain strictly in JS memory (`authSession.ts`, never `localStorage`/`sessionStorage`).
  - Central API client transparently calls `POST /api/auth/refresh` once on `401` and retries the request.
  - `<ProtectedRoute>` guards `/tickets/new` and `/admin`; unauthorized actions and navigation links are hidden based on user role.

---

## Configuration & Secrets Setup (Required Before Running)

No connection strings or signing secrets are stored in `appsettings.json`. Configure them outside source control:

### Option A: Local Development via `dotnet user-secrets`

```powershell
cd backend/src/TicketTracker.Api

dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=localhost;Database=TicketTrackerDb;Trusted_Connection=True;TrustServerCertificate=True;"
dotnet user-secrets set "Jwt:SigningKey" "replace-with-a-random-32-plus-character-signing-secret"

# Optional: bootstrap an initial Admin account on startup
dotnet user-secrets set "SeedAdmin:Email" "admin@tickettracker.local"
dotnet user-secrets set "SeedAdmin:Password" "StrongAdmin#Pass123!"
dotnet user-secrets set "SeedAdmin:FullName" "System Administrator"
```

### Option B: Environment Variables

| Variable | Purpose | Required |
| :--- | :--- | :--- |
| `ConnectionStrings__DefaultConnection` | SQL Server connection string (use least-privilege login in production) | **Yes** |
| `Jwt__SigningKey` | HMAC-SHA256 signing key (minimum 32 characters) | **Yes** |
| `Jwt__AccessTokenMinutes` | Access token lifetime in minutes (default `15`) | No |
| `Jwt__RefreshTokenDays` | Refresh token lifetime in days (default `7`) | No |
| `SeedAdmin__Email` / `SeedAdmin__Password` | Optional initial Admin account seeded idempotently on startup | No |
| `Cors__AllowedOrigins__0` | Allowed frontend origin(s) (`http://localhost:5173`, `http://localhost:3000`) | No |
| `Security__EnforceHttps` | Enforce HSTS + HTTPS redirection (`true` in Production, `false` in Development) | No |
| `Database__ApplyMigrationsOnStartup` | Apply EF Core migrations on boot (`true` in Development/Docker, `false` in Production) | No |

---

## Database Setup & Least-Privilege Permissions

EF Core SQL Server migrations live under `backend/src/TicketTracker.Api/Data/Migrations`.

1. **Apply migrations (using a DBA/migration account in production, or automatically in Development):**
   ```powershell
   dotnet ef database update --project backend/src/TicketTracker.Api --startup-project backend/src/TicketTracker.Api
   ```
2. **Provision least-privilege runtime DB user (Production):**
   Execute [least-privilege-setup.sql](backend/database/least-privilege-setup.sql) with a DBA login to create `ticket_tracker_app` with `SELECT, INSERT, UPDATE, DELETE` permissions only on application tables (no `db_owner`, no `sa`, no DDL privileges).

---

## Running Locally

### Option 1: Run Backend + Frontend Separately

1. **Start the Backend API** (after setting User Secrets or env vars above):
   ```powershell
   dotnet run --project backend/src/TicketTracker.Api
   ```
   - API base URL: `http://localhost:5172`
   - Swagger UI (with Bearer JWT auth): `http://localhost:5172/swagger`
   - Health check: `http://localhost:5172/health`

2. **Start the Frontend:**
   ```powershell
   cd frontend
   npm install
   npm run dev
   ```
   - Open `http://localhost:5173` (Vite proxies `/api/*` to `http://localhost:5172`).

### Option 2: Run Full Stack with Docker Compose

```powershell
cp .env.example .env
# Edit .env with strong values for MSSQL_SA_PASSWORD and JWT_SIGNING_KEY
docker compose up --build
```
- Frontend (Nginx): `http://localhost:3000`
- Backend API & Swagger: `http://localhost:5172/swagger`
- SQL Server 2022: `localhost:1433`

---

## Running Tests & Quality Checks

### Backend (xUnit)

```powershell
dotnet test backend/TicketTracker.sln
```

### Frontend (TypeScript, ESLint, Vitest, Production Build)

```powershell
cd frontend
npm run typecheck
npm run lint
npm test
npm run build
```

---

## API Reference

All payloads use `snake_case` fields and enums (`open`, `in_progress`, `closed`; `low`, `medium`, `high`). Errors return RFC 9457 `ProblemDetails` / `ValidationProblemDetails`.

### Auth Endpoints
| Method | Endpoint | Auth | Description |
| :--- | :--- | :--- | :--- |
| `POST` | `/api/auth/register` | `Admin` | Admin-only registration of a new `Agent` or `Admin` user (does not alter Admin's session) |
| `POST` | `/api/auth/login` | Public (rate-limited, lockout) | Authenticates user, returns access token + `HttpOnly` refresh cookie |
| `POST` | `/api/auth/refresh` | `HttpOnly` cookie (rate-limited) | Rotates refresh token (with reuse detection) and issues a new access token |
| `POST` | `/api/auth/logout` | Public | Revokes current refresh token and clears cookie |
| `GET` | `/api/auth/me` | Bearer JWT | Returns current user info and roles |

### Ticket Endpoints
| Method | Endpoint | Auth | Description |
| :--- | :--- | :--- | :--- |
| `GET` | `/api/tickets` | `Agent` / `Admin` | Paginated list supporting `?status=`, `?priority=`, `?assignedToUserId=`, `?search=`, `?page=1`, `?pageSize=10` |
| `GET` | `/api/tickets/assignees` | `Agent` / `Admin` | List registered users available for filtering/assignment |
| `GET` | `/api/tickets/{id}` | `Agent` / `Admin` | View single ticket |
| `GET` | `/api/tickets/summary` | `Agent` / `Admin` | SQL `GROUP BY` counts per status & priority |
| `POST` | `/api/tickets` | `Agent` / `Admin` | Create ticket (Admin may also set `assigned_to_user_id`) |
| `PUT` | `/api/tickets/{id}` | `Agent` / `Admin` | Update ticket (Admin may also update `assigned_to_user_id`) |
| `PATCH` | `/api/tickets/{id}/status` | `Agent` / `Admin` | Update ticket status |
| `PATCH` | `/api/tickets/{id}/assign` | `Admin` | Assign or unassign a ticket to a user |
| `DELETE` | `/api/tickets/{id}` | `Agent` / `Admin` | Delete ticket |

### Admin Endpoints
| Method | Endpoint | Auth | Description |
| :--- | :--- | :--- | :--- |
| `GET` | `/api/admin/users` | `Admin` | List registered users and roles |
| `PUT` | `/api/admin/users/{userId}/role` | `Admin` | Assign `Agent` or `Admin` role |
| `GET` | `/api/admin/tickets/status-by-assignee` | `Admin` | Ticket status breakdown (`open`, `in_progress`, `closed`) per user |
| `DELETE` | `/api/admin/tickets/closed` | `Admin` | Bulk purge closed tickets |

---

## Assumptions & Trade-Offs

1. **Closed Support Portal & Admin Provisioning:** Every ticket endpoint (`GET`, `POST`, `PUT`, `PATCH`, `DELETE`) requires an authenticated `Agent` or `Admin` JWT, and new user registration (`POST /api/auth/register`) is restricted strictly to `Admin` users. Initial Admin bootstrap uses `SeedAdmin` configuration outside source code.
2. **In-Memory Access Token + `HttpOnly` Refresh Cookie:** Avoids `localStorage` XSS exposure while retaining seamless page-reload persistence via silent refresh (`POST /api/auth/refresh`) over same-origin Vite/Nginx proxying (`SameSite=Strict`).
3. **Testing Provider:** Integration tests use EF Core SQLite (`:memory:`) with real relational SQL and full ASP.NET Core Identity + JWT + RateLimiter pipelines so CI runs without requiring a live SQL Server daemon.



<!-- 
Temp ID Pass for Admin
email:admin@tickettracker.loca
pass:Admin#Local123!
 -->