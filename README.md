# Report Jobs — Background Jobs & Scheduling

A report generator built with ASP.NET Core 10, Hangfire, SQL Server, and a small Angular dashboard. This is project 5 of a [backend portfolio](../ROADMAP.md). This is also the first project in the portfolio with a real frontend — background job status is naturally something people want to *watch happen*, which is worth showing visually rather than only through Swagger.

## What this project shows

- **Fire-and-forget jobs.** `POST /api/reports` returns right away with status `Pending`; the actual report runs on a background worker thread, not on the request.
- **A recurring job.** A daily sales summary (`daily-sales-summary`) is registered on startup with a cron schedule and runs automatically — no user action needed. You can trigger it manually from the Hangfire dashboard's "Trigger now" button for a demo.
- **Scheduled (delayed) jobs.** `POST /api/reports/schedule` runs a report at a specific future time instead of immediately.
- **Real retries, not simulated randomness.** A report can be asked to fail a controlled number of times before succeeding (`simulateFailuresBeforeSuccess`), so a demo can reliably show either outcome on demand: "recovered after retrying" or "gave up after exhausting all attempts" — instead of hoping bad luck happens to strike during a demo.
- **Hangfire's retry mechanism, but our own "give up" decision.** Hangfire's `[AutomaticRetry]` is just what re-runs the job method after a delay. Deciding a report has failed *permanently* (and recording that) is this project's own code, decoupled from Hangfire's internal retry bookkeeping — see `ReportProcessor` for why.
- **A live dashboard.** The Angular frontend polls for status every 2 seconds, so a report visibly moves from Pending → Processing → Completed/Failed without refreshing the page. Hangfire's own dashboard (`/hangfire`) is also available for the "ops" view of the same jobs.

## Two real problems found while building this (and how they were fixed)

**1. Hangfire connects to the database before the app gets a chance to create it.** Unlike EF Core's `DbContext` (which only connects when actually queried), Hangfire's SQL Server storage connects and installs its own schema the moment it's configured — which happens during service registration, *before* this project's own migration step would otherwise run. On a brand-new database, Hangfire's connection failed outright. The fix: run the database migration manually, directly, before `AddHangfire(...)` is ever called — not after the app has started serving requests.

**2. The usual "swap the provider for tests" trick doesn't work for Hangfire.** Every other project in this portfolio swaps a real backend for an in-memory one *after* the host is built, inside a test factory's `ConfigureServices`. That doesn't work here, because Hangfire's storage is already connected by the time a test factory gets a chance to intervene. The fix: branch on the ASP.NET Core *environment* instead, once, directly in `Program.cs` — the `Testing` environment (set by the test factory) gets fully in-memory EF Core and Hangfire storage from the start; everything else gets the real SQL Server-backed versions. A related discovery: Hangfire's retry delays are hardcoded by default, so a test proving retry behavior would otherwise sit through real backoff delays — those are also environment-aware now (near-instant in tests, realistic backoff in production), configured as one global retry filter instead of a `[AutomaticRetry]` attribute per job method.

## Running locally

You need the .NET 10 SDK, Node.js/npm, and SQL Server LocalDB (no setup needed — Hangfire and this project's own tables share the same database automatically).

**Backend:**
```bash
cd backend/src/ReportJobs.Api
dotnet run
```
Swagger: `http://localhost:5611/swagger`. Hangfire's own dashboard: `http://localhost:5611/hangfire` (deliberately left open with no login — this is a local demo, not a production deployment).

**Frontend** (in a second terminal):
```bash
cd frontend
npm install
npm start
```
Dashboard: `http://localhost:4200`.

## API

| Method | Route | What it does |
|---|---|---|
| POST | `/api/reports` | Enqueue a report to run now |
| POST | `/api/reports/schedule` | Schedule a report to run at a future UTC time |
| GET | `/api/reports` | List the 50 most recent reports |
| GET | `/api/reports/{id}` | Get one report's status |

`CreateReportRequest` / `ScheduleReportRequest` take `reportType` (`DailySummary` or `WeeklySummary`) and `simulateFailuresBeforeSuccess` (0-3; 3 or more exhausts all attempts and ends in `Failed`).

## Tests

```bash
cd backend
dotnet test
```

6 tests: normal completion, recovering after simulated failures, permanently failing after exhausting attempts, a scheduled (delayed) report, 404 for an unknown id, and list ordering. These run with the `Testing` environment — fully in-memory EF Core and Hangfire storage, real background processing and real retries, just not backed by SQL Server — and finish in a few seconds rather than sitting through realistic backoff delays.

The frontend has a couple of basic component tests (`npm test` from `frontend/`); the real verification for the UI was running it against the live backend and watching report status update across all four states.

## Folder structure

```
05-report-jobs/
  backend/
    ReportJobs.slnx
    dotnet-tools.json
    src/ReportJobs.Api/
      Controllers/
      Data/               # DbContext, seeder, migrations
      Jobs/                # ReportProcessor - the one place that runs a report
      Models/
        Entities/
        Dtos/
    tests/ReportJobs.Tests/
      Integration/
  frontend/
    src/app/
      models/
      services/
      reports-dashboard/   # the one page: request a report, watch the history table update
```

## Next steps (not yet done)

Docker, automatic testing on every push (CI/CD), and putting this online with a live link — still to do for every project in the portfolio, see [ROADMAP.md](../ROADMAP.md).
