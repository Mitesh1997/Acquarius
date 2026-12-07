# Support Ticket Tracker

A full-stack **Support Ticket Tracker** built for the Senior Full Stack Engineer Technical Assessment using **ASP.NET Core Web API (.NET 10)**, **Entity Framework Core**, **SQL Server**, **xUnit**, and **React + TypeScript**.

Part 2 code reviews and the optional Bonus AI/LLM design answer are in [REVIEW.md](./REVIEW.md).

---

## Architecture Overview

```mermaid
flowchart LR
    UI["React + TypeScript SPA (Vite)"] -->|"REST JSON / ProblemDetails (/api/*)"| API["ASP.NET Core Web API"]
    API -->|"Controller -> ITicketService"| SVC["TicketService (Business Logic & Validation)"]
    SVC -->|"EF Core LINQ & SQL GROUP BY"| DB[("SQL Server (Tickets Table + Indexes)")]
```

### Repository Structure

```text
.
├── .github/workflows/ci.yml              # CI pipeline: backend build/tests + frontend typecheck/lint/tests/build
├── backend/
│   ├── TicketTracker.sln
│   ├── src/TicketTracker.Api/
│   │   ├── Controllers/                  # HTTP endpoints & OpenAPI annotations
│   │   ├── Data/                         # TicketDbContext, Fluent API config, EF Core migrations
│   │   ├── Domain/                       # Ticket entity & TicketStatus / TicketPriority enums
│   │   ├── DTOs/                         # Request/response contracts & validation rules
│   │   ├── Middleware/                   # GlobalExceptionHandler (RFC 9457 ProblemDetails)
│   │   ├── Serialization/                # Snake-case enum model binding for query params
│   │   ├── Services/                     # ITicketService & TicketService
│   │   ├── Dockerfile
│   │   └── Program.cs
│   └── tests/TicketTracker.Tests/        # xUnit unit + WebApplicationFactory integration tests
├── frontend/
│   ├── src/
│   │   ├── api/                          # Typed fetch client + ProblemDetails error parser
│   │   ├── components/                   # SummaryPanel, TicketForm, TicketFilters, TicketList, TicketModal, ConfirmDialog
│   │   ├── hooks/                        # useDebounce hook
│   │   ├── styles/                       # Responsive desktop/mobile CSS
│   │   ├── test/                         # Vitest + React Testing Library specs
│   │   └── types/                        # Strict TypeScript domain & API models (no `any`)
│   ├── Dockerfile
│   └── nginx.conf
├── docker-compose.yml                    # SQL Server 2022 + API + Nginx Frontend
├── README.md
└── REVIEW.md                             # Part 2 C# & SQL reviews + Bonus AI/LLM answer
```

---

## Technology Choices & Rationale

| Area | Choice | Why |
| :--- | :--- | :--- |
| **Backend** | ASP.NET Core Web API (`net10.0`, `.NET 8+` compatible) | Strong typing, built-in DI, `IExceptionHandler` `ProblemDetails`, `TimeProvider` abstraction, and first-class OpenAPI support. |
| **ORM & Migrations** | Entity Framework Core + SQL Server | Clean migrations, parameterized queries, `AsNoTracking()` projections, and SQL-side `GroupBy` aggregations for `/api/tickets/summary`. |
| **API Docs** | Swashbuckle (`SwaggerGen` / `SwaggerUI`) | Interactive OpenAPI UI at `/swagger` with snake-case enum dropdowns matching the JSON contract. |
| **Backend Tests** | xUnit + `WebApplicationFactory` + SQLite (`:memory:`) | Exercises the full HTTP pipeline, model binding, validation, `LIKE` escaping, and SQL `GROUP BY` queries quickly and deterministically without requiring a live SQL Server daemon during CI. |
| **Frontend** | React 19 + TypeScript + Vite | Fast dev/build tooling, strict `tsc --noEmit` (`noImplicitAny`), ESLint (`@typescript-eslint/no-explicit-any: error`), and zero heavy UI framework overhead. |
| **Frontend Tests** | Vitest + React Testing Library | Verifies client-side validation, API rendering, filtering, delete confirmation, and error handling. |

---

## Prerequisites

- **.NET SDK 10.0** (or compatible `.NET 8+` SDK if retargeted)
- **Node.js 20+** and **npm 10+**
- **SQL Server** (LocalDB, SQL Server Developer/Express, Azure SQL, or **Docker**)

---

## Environment Variables & Configuration

### Backend (`backend/src/TicketTracker.Api/appsettings.json`)

| Key / Environment Variable | Purpose | Default |
| :--- | :--- | :--- |
| `ConnectionStrings__DefaultConnection` | SQL Server connection string | `Server=localhost;Database=TicketTrackerDb;Trusted_Connection=True;TrustServerCertificate=True;` |
| `Cors__AllowedOrigins__0` | Allowed frontend origin(s) | `http://localhost:5173`, `http://localhost:3000` |
| `Swagger__Enabled` | Expose `/swagger` outside Development | `true` |
| `Database__ApplyMigrationsOnStartup` | Run `MigrateAsync()` on boot (`true` in `appsettings.Development.json` and Docker) | `false` (`appsettings.json`) |

### Frontend (`frontend/.env.example`)

Copy `frontend/.env.example` to `frontend/.env` only if you need to override defaults:

| Variable | Purpose | Default |
| :--- | :--- | :--- |
| `VITE_API_BASE_URL` | Explicit backend origin when not using Vite/Nginx proxy | Empty (uses relative `/api/*`) |
| `VITE_PROXY_TARGET` | Vite dev server proxy target for `/api/*` | `http://localhost:5172` |

---

## Database Setup & Migrations

EF Core SQL Server migrations are committed under `backend/src/TicketTracker.Api/Data/Migrations`.

To apply migrations to a local SQL Server instance:

```powershell
# Optional: override connection string via environment variable
$env:ConnectionStrings__DefaultConnection = "Server=localhost;Database=TicketTrackerDb;Trusted_Connection=True;TrustServerCertificate=True;"

dotnet ef database update --project backend/src/TicketTracker.Api --startup-project backend/src/TicketTracker.Api
```

*(Schema details: `Tickets` table with `Title` `nvarchar(120)` required, `Description` `nvarchar(2000)` nullable, `Status` and `Priority` stored as readable snake-case strings with SQL `CHECK` constraints, plus indexes on `(Status, CreatedAt)`, `Priority`, and `CreatedAt`.)*

---

## Running Locally

### Option 1: Run Backend + Frontend Separately

1. **Start the Backend API:**
   ```powershell
   dotnet run --project backend/src/TicketTracker.Api
   ```
   - API base URL: `http://localhost:5172`
   - Swagger UI: `http://localhost:5172/swagger`
   - Health check: `http://localhost:5172/health`

2. **Start the Frontend:**
   ```powershell
   cd frontend
   npm install
   npm run dev
   ```
   - Open `http://localhost:5173` (Vite automatically proxies `/api/*` to `http://localhost:5172`).

### Option 2: Run Full Stack with Docker Compose

```powershell
docker compose up --build
```
- Frontend (Nginx): `http://localhost:3000`
- Backend API & Swagger: `http://localhost:5172/swagger`
- SQL Server 2022: `localhost:1433` (migrations apply automatically on API startup in compose).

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

All payloads use consistent `snake_case` field names (`id`, `title`, `description`, `status`, `priority`, `created_at`, `updated_at`) and snake-case enum values (`open`, `in_progress`, `closed`; `low`, `medium`, `high`). Errors follow RFC 9457 `ProblemDetails` / `ValidationProblemDetails`.

| Method | Endpoint | Description | Status Codes |
| :--- | :--- | :--- | :--- |
| `GET` | `/api/tickets` | Paginated list supporting `?status=`, `?priority=`, `?search=` (title substring), `?page=1`, `?pageSize=10` (max 50) | `200`, `400` |
| `GET` | `/api/tickets/{id}` | Retrieve a single ticket | `200`, `404` |
| `POST` | `/api/tickets` | Create a ticket (`title` required <= 120 chars; defaults `status=open`, `priority=medium`) | `201`, `400` |
| `PUT` | `/api/tickets/{id}` | Update `title`, `description`, `status`, `priority` | `200`, `400`, `404` |
| `PATCH` | `/api/tickets/{id}/status` | Quick status update (`{ "status": "in_progress" }`) | `200`, `400`, `404` |
| `DELETE` | `/api/tickets/{id}` | Delete a ticket | `204`, `404` |
| `GET` | `/api/tickets/summary` | Ticket totals per `status` and per `priority` computed via SQL `GROUP BY` | `200` |

---

## Assumptions & Trade-Offs

1. **IDs (`int` identity):** Used auto-increment `int` primary keys (`1, 2, 3...`) for simplicity and readable URLs (`/api/tickets/1`), matching the C#/SQL samples in Part 2. In a multi-tenant or public-facing system, `Guid` or ULID public IDs would prevent ID enumeration.
2. **Optional `description`:** The specification marks `title` as `(required, max 120 characters)` without marking `description` required, so `description` is nullable and capped at `2000` characters to guard against unbounded payloads.
3. **Snake-case JSON contract:** Configured JSON serialization and custom query model binding so `created_at`, `updated_at`, `in_progress`, etc. match the specification verbatim while keeping idiomatic PascalCase C# properties internally.
4. **No authentication gate on core CRUD:** Authentication was listed under *Nice to have (not required)*. Leaving endpoints directly accessible ensures frictionless evaluation in Swagger and the UI; adding JWT Bearer auth and `[Authorize]` on mutating endpoints is straightforward.
5. **SQLite in-memory for automated tests:** Integration tests swap SQL Server for an in-memory SQLite connection via `WebApplicationFactory` so real SQL queries (`GROUP BY`, `LIKE ... ESCAPE`, `CHECK` constraints) run in seconds in any CI environment without requiring SQL Server installed.

---

## What I Would Improve With More Time

- **Authentication & RBAC:** Add ASP.NET Core Identity / JWT authentication so support agents can sign in and audit logs record `updated_by`.
- **Optimistic Concurrency:** Add a SQL Server `rowversion` concurrency token (`[Timestamp]`) to prevent silent lost updates when two agents edit the same ticket concurrently.
- **Keyset Pagination & Sorting:** Support configurable sorting (`created_at`, `priority`) and keyset pagination for large ticket volumes.
- **SQL Server Integration Test Container:** Run integration tests against an ephemeral SQL Server container via Testcontainers in CI alongside fast unit tests.
- **End-to-End Browser Tests:** Add Playwright specs covering responsive desktop/mobile workflows end-to-end.
