# Expense Tracker (MAUI + REST/gRPC backend)

Projekat je organizovan kao proizvodni skeleton sa offline-first klijentom i backend sinhronizacijom.

## Šta dobijaš

- `ExpenseTracker.App` (MAUI frontend)
  - Lokalni offline store (`expense-state.json` u `FileSystem.AppDataDirectory`)
  - Pending mutation queue (`Upsert`/`Delete`)
  - Ekran za unos troškova, listu, delete i manual `Sync Now`
- `ExpenseTracker.Backend` (ASP.NET Core API)
  - SQLite persistence
  - REST endpointi (`/api/v1/*`)
  - gRPC servis (`ExpenseSync.Sync`)
  - Jedan sync engine za REST i gRPC
- `ExpenseTracker.AppHost` (.NET Aspire orchestracija)
  - Pokretanje backend resursa kroz Aspire dashboard
  - Fiksni backend endpointi za lokalni dev (`https://localhost:7024`, `http://localhost:5019`)
  - Centralizovan local-dev entrypoint
  - SQLite resource (persistovan pod `.aspire-data/sqlite/expense-tracker.db`)
- `ExpenseTracker.ServiceDefaults`
  - OpenTelemetry, health checks, service discovery i resilience defaults
- `ExpenseTracker.Contracts`
  - Shared DTO kontrakti između frontend i backend sloja

## Arhitektura

- `Contracts` je zajednički model protokola.
- `Backend` ima:
  - `Data/ExpenseDbContext.cs`
  - `Services/SyncEngine.cs` (core business logika sync-a)
  - `Endpoints/ExpenseEndpoints.cs` (REST)
  - `Grpc/ExpenseSyncGrpcService.cs` + `Protos/expense_sync.proto` (gRPC)
- `Aspire` ima:
  - `AppHost/AppHost.cs` (resource orchestration)
  - `ServiceDefaults/Extensions.cs` (observability + health + discovery)
- `MAUI` ima:
  - `Services/FileLocalExpenseStore.cs` (offline storage)
  - `Services/ExpenseRepository.cs` (lokalne izmene + sync orkestracija)
  - `Services/RestSyncClient.cs` (HTTP sync klijent)
  - `ViewModels/MainPageViewModel.cs` + `MainPage.xaml`

## Pokretanje kroz .NET Aspire (preporučeno)

```bash
dotnet run --project ExpenseTracker.AppHost/ExpenseTracker.AppHost.csproj
```

Posle starta dobijaš dashboard URL u terminalu. Tu vidiš `backend` resource i njegove aktivne endpoint URL-ove.
Backend endpoint ostaje stabilan za MAUI: `https://localhost:7024`.
SQLite podaci se čuvaju u `.aspire-data/sqlite/expense-tracker.db`.

## Sync model (real-world)

1. Klijent snimi trošak lokalno i označi ga kao `PendingOperation`.
2. `Sync` šalje `upserts` i `deletes` uz `sinceUtc`.
3. Backend radi merge po `UpdatedAtUtc` (last-write-wins):
   - Ako je server noviji, vraća konflikt.
   - Inače prihvata mutaciju.
4. Backend vraća promene od `sinceUtc` + `serverTimestampUtc`.
5. Klijent primeni snapshot i očisti potvrđene pending mutacije.

## Pokretanje backend-a

```bash
dotnet restore ExpenseTracker.Backend/ExpenseTracker.Backend.csproj
dotnet run --project ExpenseTracker.Backend/ExpenseTracker.Backend.csproj
```

Health check:

```bash
curl https://localhost:7024/api/v1/health -k
```

## Pokretanje MAUI app-a

U ovom okruženju MAUI workloads nisu instalirani globalno (potrebne su elevated privilegije), pa frontend build zahteva:

```bash
dotnet workload install maui
```

Nakon toga možeš pokrenuti target po platformi (Android/iOS/Windows/MacCatalyst) iz IDE-a ili `dotnet build/run` za konkretan target framework.

## Korisni fajlovi

- REST primeri: `ExpenseTracker.Backend/ExpenseTracker.Backend.http`
- gRPC proto: `ExpenseTracker.Backend/Protos/expense_sync.proto`
