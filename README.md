# Expense Tracker

A production-ready offline-first expense tracking application built with **.NET MAUI** (mobile/desktop frontend) and **ASP.NET Core** (REST + gRPC backend), orchestrated via **.NET Aspire**.

---

## Solution Structure

| Project | Type | Purpose |
|---|---|---|
| `ExpenseTracker.App` | .NET MAUI | Cross-platform frontend (Android, iOS, macOS Catalyst, Windows) |
| `ExpenseTracker.App.Core` | Class Library (net10.0) | Shared app logic: models, interfaces, `ExpenseRepository` |
| `ExpenseTracker.Backend` | ASP.NET Core Web API | REST + gRPC-Web backend with SQLite |
| `ExpenseTracker.AppHost` | .NET Aspire AppHost | Local dev orchestration and dashboard |
| `ExpenseTracker.ServiceDefaults` | Class Library | OpenTelemetry, health checks, service discovery |
| `ExpenseTracker.Contracts` | Class Library (netstandard2.1) | Shared DTOs between frontend and backend |
| `ExpenseTracker.Tests` | xUnit Test Project | Unit tests for sync engine and repository |

---

## Architecture

```
┌─────────────────────────────────────────────┐
│              ExpenseTracker.App              │
│  (MAUI — Android / iOS / macOS / Windows)   │
│                                             │
│  MainPage ──► MainPageViewModel             │
│                    │                        │
│             ExpenseRepository               │  ← App.Core
│            /              \                 │
│   FileLocalExpenseStore  ISyncClient        │  ← App.Core
│   (offline JSON store)   /         \        │
│                RestSyncClient  GrpcSyncClient│
└──────────────────┬──────────────────────────┘
                   │  HTTP/gRPC-Web
┌──────────────────▼──────────────────────────┐
│           ExpenseTracker.Backend             │
│                                             │
│  REST  /api/v1/sync ──► SyncEngine          │
│  gRPC  ExpenseSync.Sync ──► SyncEngine      │
│                    │                        │
│             ExpenseDbContext                │
│                  SQLite                     │
└─────────────────────────────────────────────┘
```

### Sync model

1. Client saves an expense locally and marks it as `PendingOperation.Upsert` or `PendingOperation.Delete`.
2. On sync, the client sends all pending mutations plus a `SinceUtc` cursor.
3. Backend applies a **last-write-wins** merge by `UpdatedAtUtc`:
   - If the server record is newer → conflict reported, client mutation rejected.
   - Otherwise → mutation accepted.
4. Backend returns all changes since `SinceUtc` and a new `ServerTimestampUtc`.
5. Client applies the server snapshot, clears confirmed pending mutations, and persists the new timestamp.

---

## Backend — REST API

Base URL: `https://localhost:7024` (dev)

All endpoints except `/api/v1/health` require the `X-Api-Key` header.

| Method | Path | Description |
|---|---|---|
| `GET` | `/api/v1/health` | Health check (no auth required) |
| `GET` | `/api/v1/expenses?userId=` | List expenses for a user |
| `POST` | `/api/v1/expenses/upsert` | Single upsert via sync engine |
| `POST` | `/api/v1/expenses/delete` | Single soft-delete via sync engine |
| `POST` | `/api/v1/sync` | Batch sync (upserts + deletes) |

### gRPC

Service: `ExpenseSync.Sync` (proto at `ExpenseTracker.Backend/Protos/expense_sync.proto`)

gRPC-Web is enabled — works over HTTP/1.1, compatible with all MAUI platforms.

Send `x-api-key` metadata with every call when API key auth is configured.

---

## Authentication

Authentication uses a shared **API key** passed as an HTTP header (`X-Api-Key`) or gRPC metadata (`x-api-key`).

Configure the key in `appsettings.json`:

```json
{
  "Auth": {
    "ApiKey": "your-secret-key"
  }
}
```

If `Auth:ApiKey` is empty or missing, all requests are allowed (open dev mode).

The development key is set in `appsettings.Development.json`:

```
"ApiKey": "dev-api-key-change-in-production"
```

In the MAUI app, enter the key in **Sync Settings → API key**.

---

## Running the Backend

### Via .NET Aspire (recommended)

```bash
dotnet run --project ExpenseTracker.AppHost/ExpenseTracker.AppHost.csproj
```

The Aspire dashboard URL is printed in the terminal. The backend is always available at:
- HTTPS: `https://localhost:7024`
- HTTP: `http://localhost:5019`

SQLite data is persisted at `.aspire-data/sqlite/expense-tracker.db`.

### Standalone

```bash
dotnet run --project ExpenseTracker.Backend/ExpenseTracker.Backend.csproj
```

Health check:

```bash
curl https://localhost:7024/api/v1/health -k
```

---

## Running the MAUI App

MAUI workloads must be installed first (requires elevated privileges):

```bash
sudo dotnet workload install maui
```

Then build and run for your target platform from the IDE, or:

```bash
dotnet build ExpenseTracker.App/ExpenseTracker.App.csproj -f net10.0-maccatalyst
```

The app defaults to `https://localhost:7024`. Change the base URL and API key in the **Sync Settings** section, then tap **Sync Now**. Toggle the **Protocol** switch to use gRPC-Web instead of REST.

---

## Database Migrations

The backend uses EF Core migrations. On startup, `MigrateAsync()` is called automatically and applies any pending migrations.

To add a new migration after changing the model:

```bash
dotnet ef migrations add <MigrationName> \
  --project ExpenseTracker.Backend/ExpenseTracker.Backend.csproj \
  --startup-project ExpenseTracker.Backend/ExpenseTracker.Backend.csproj
```

---

## Tests

```bash
dotnet test ExpenseTracker.Tests/ExpenseTracker.Tests.csproj
```

**22 tests, all passing.**

| Suite | Tests |
|---|---|
| `SyncEngineTests` | New upsert, update wins, conflict (stale upsert), delete existing, delete tombstone, conflict (stale delete), `SinceUtc` filtering, user isolation, currency normalization, fallback currency, server timestamp |
| `ExpenseRepositoryTests` | Add expense, empty currency default, zero/negative amount throws, delete existing, delete non-existing (no-op), sync confirms mutations, conflict preserved, server timestamp persisted, `SinceUtc` forwarded |

Tests use an in-memory SQLite database (explicit open connection) and Moq for interface mocking.

---

## Sync Protocol (REST vs gRPC-Web)

The MAUI app supports two sync transports, selectable at runtime via the **Protocol** toggle in Sync Settings:

| | REST | gRPC-Web |
|---|---|---|
| Transport | HTTP/1.1 or HTTP/2 | HTTP/1.1 (gRPC-Web) |
| Payload | JSON | Protobuf |
| Works on all MAUI platforms | ✓ | ✓ |

The selected protocol is persisted in `Preferences` and takes effect on the next app launch.

---

## Project Files of Interest

| File | Description |
|---|---|
| `ExpenseTracker.Backend/Protos/expense_sync.proto` | gRPC service definition |
| `ExpenseTracker.Backend/Services/SyncEngine.cs` | Core sync business logic |
| `ExpenseTracker.Backend/Auth/ApiKeyAuthenticationHandler.cs` | API key auth handler |
| `ExpenseTracker.Backend/Migrations/` | EF Core migration history |
| `ExpenseTracker.App.Core/Services/ExpenseRepository.cs` | Offline store + sync orchestration |
| `ExpenseTracker.App/Services/RestSyncClient.cs` | HTTP sync client |
| `ExpenseTracker.App/Services/GrpcSyncClient.cs` | gRPC-Web sync client |
| `ExpenseTracker.Backend/ExpenseTracker.Backend.http` | REST request examples |

---

## Tech Stack

- **.NET 10** / C# 13
- **.NET MAUI** — cross-platform UI
- **ASP.NET Core Minimal APIs** — REST
- **Grpc.AspNetCore** + **gRPC-Web** — binary transport
- **Entity Framework Core 10** + **SQLite** — persistence
- **.NET Aspire 13** — local dev orchestration
- **xUnit** + **Moq** — unit testing
- **OpenTelemetry** — observability
