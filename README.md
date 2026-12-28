# Report Jobs — Background Jobs & Scheduling

A report generator built with ASP.NET Core 10, Hangfire, SQL Server, and a small Angular dashboard. This is project 5 of a [backend portfolio](../ROADMAP.md). This is also the first project in the portfolio with a real frontend — background job status is naturally something people want to *watch happen*, which is worth showing visually rather than only through Swagger.

## What this project shows

- **Fire-and-forget jobs.** `POST /api/reports` returns right away with status `Pending`; the actual report runs on a background worker thread, not on the request.
- **A recurring job.** A daily sales summary (`daily-sales-summary`) is registered on startup with a cron schedule and runs automatically — no user action needed. You can trigger it manually from the Hangfire dashboard's "Trigger now" button for a demo.
- **Scheduled (delayed) jobs.** `POST /api/reports/schedule` runs a report at a specific future time instead of immediately.
- **Real retries, not simulated randomness.** A report can be asked to fail a controlled number of times before succeeding (`simulateFailuresBeforeSuccess`), so a demo can reliably show either outcome on demand: "recovered after retrying" or "gave up after exhausting all attempts" — instead of hoping bad luck happens to strike during a demo.
- **Hangfire's retry mechanism, but our own "give up" decision.** Hangfire's `[AutomaticRetry]` is just what re-runs the job method after a delay. Deciding a report has failed *permanently* (and recording that) is this project's own code, decoupled from Hangfire's internal retry bookkeeping — see `ReportProcessor` for why.
- **A live dashboard.** The Angular frontend polls for status every 2 seconds, so a report visibly moves from Pending → Processing → Completed/Failed without refreshing the page. Hangfire's own dashboard (`/hangfire`) is also available for the "ops" view of the same jobs.
- **A real ETL pipeline, not just background jobs.** A recurring job (`etl-daily-sales-rollup`) extracts every `Sale`, transforms it in SQL (a CTE grouping by day/product, then two window functions — `RANK` and a running `SUM`), and loads the result into a separate `DailySalesSummaries` table, replacing it wholesale each run so the job is safe to re-trigger. See `Etl/SalesEtlService.cs`.
- **Window functions and CTEs, written as real SQL, not LINQ.** Both the ETL job and the ad-hoc `GET /api/sales-reporting/top-products` endpoint use `RANK`/`ROW_NUMBER` over a CTE via EF Core's `Database.SqlQuery<T>` — the point is showing the actual SQL, not hiding it behind the ORM.
- **Transaction isolation levels, proven, not just described.** Two tests in `tests/.../SqlServer/IsolationLevelDemoTests.cs` open two real concurrent connections against real SQL Server LocalDB and show, by timing, that READ COMMITTED lets a row change mid-transaction (a non-repeatable read) while REPEATABLE READ blocks the other transaction until the first commits.
- **An execution plan investigation with genuinely measured numbers**, including a case where adding an index made no difference and a documented reason why — see "SQL depth" below.

## Two real problems found while building this (and how they were fixed)

**1. Hangfire connects to the database before the app gets a chance to create it.** Unlike EF Core's `DbContext` (which only connects when actually queried), Hangfire's SQL Server storage connects and installs its own schema the moment it's configured — which happens during service registration, *before* this project's own migration step would otherwise run. On a brand-new database, Hangfire's connection failed outright. The fix: run the database migration manually, directly, before `AddHangfire(...)` is ever called — not after the app has started serving requests.

**2. The usual "swap the provider for tests" trick doesn't work for Hangfire.** Every other project in this portfolio swaps a real backend for an in-memory one *after* the host is built, inside a test factory's `ConfigureServices`. That doesn't work here, because Hangfire's storage is already connected by the time a test factory gets a chance to intervene. The fix: branch on the ASP.NET Core *environment* instead, once, directly in `Program.cs` — the `Testing` environment (set by the test factory) gets fully in-memory EF Core and Hangfire storage from the start; everything else gets the real SQL Server-backed versions. A related discovery: Hangfire's retry delays are hardcoded by default, so a test proving retry behavior would otherwise sit through real backoff delays — those are also environment-aware now (near-instant in tests, realistic backoff in production), configured as one global retry filter instead of a `[AutomaticRetry]` attribute per job method.

## SQL depth: window functions, CTEs, isolation levels, execution plans

### Window functions and CTEs

`SalesEtlService.RunAsync` (the ETL job) runs one query with a CTE and two window functions:

```sql
WITH DailyProductTotals AS (
    SELECT CAST(SoldAtUtc AS DATE) AS SaleDate, ProductName, SUM(Amount) AS TotalAmount, COUNT(*) AS TransactionCount
    FROM Sales
    GROUP BY CAST(SoldAtUtc AS DATE), ProductName
)
SELECT SaleDate, ProductName, TotalAmount, TransactionCount,
       RANK() OVER (PARTITION BY SaleDate ORDER BY TotalAmount DESC) AS RevenueRankThatDay,
       SUM(TotalAmount) OVER (PARTITION BY ProductName ORDER BY SaleDate ROWS UNBOUNDED PRECEDING) AS RunningTotalForProduct
FROM DailyProductTotals
```

`RANK` gives each product a same-day revenue leaderboard position; the running `SUM` gives each product's cumulative revenue over time. `GET /api/sales-reporting/top-products?days=7&top=3` runs a second, independent window-function query (`ROW_NUMBER`, filtered to the top N per day) directly against `Sales`, for "ad-hoc" reads that don't need the materialized table. Both go through EF Core's `Database.SqlQuery<T>` (EF Core 8+) — it maps raw SQL straight onto a plain C# record with no entity registration needed, while still safely parameterizing any interpolated C# values (`{since}`, `{topN}`) as real SQL parameters, not string concatenation.

### Transaction isolation levels

`tests/ReportJobs.Tests/SqlServer/IsolationLevelDemoTests.cs` proves, against real SQL Server LocalDB, the one difference between READ COMMITTED (SQL Server's default) and REPEATABLE READ that matters most often in practice: whether a row can change *while you're still looking at it*.

- Open a transaction, read a row's value (100).
- From a second, independent connection, try to update that same row to 150.
- Read the first transaction's row again, then commit.

**Under READ COMMITTED**: the second connection's update isn't blocked at all — it commits immediately. The first transaction's second read sees 150: a genuine *non-repeatable read*, the same row read twice in one transaction giving two different answers.

**Under REPEATABLE READ**: the second connection's update *blocks* — proven by timing, not assumed: the test gives it a 2-second window and asserts it hasn't finished, because the first transaction is still holding a shared lock on that row. Only once the first transaction commits does the second connection's update finally go through. The first transaction's second read, naturally, still sees 100.

This is deliberately *not* the classic "lost update" scenario (two concurrent read-then-write cycles racing each other) — that one depends on SQL Server's lock-conversion behavior and can resolve as a genuine deadlock rather than a clean "isolation level prevents it" story. Asserting one specific outcome there without controlling for that would have been a guess dressed up as a test, not a real demonstration.

### Execution plan analysis — including a measured non-result

An index was added expecting it to speed up the ETL rollup's full-table `GROUP BY` query. It didn't — and that's a genuine, measured finding, not a guess:

| Query | Before index | After index |
|---|---|---|
| ETL rollup (`GROUP BY` over **all** 300,000 seeded rows, no `WHERE`) | 2,304 logical reads | 2,190 logical reads (~5% less — negligible) |
| `top-products` (same table, `WHERE SoldAtUtc >= <last 7 days>`) | 2,304 logical reads | **24 logical reads** (~96× fewer) |

**Why the first query barely changed**: it has no `WHERE` clause — it touches every row in the table regardless. A scan is already close to optimal for that access pattern; no index built on this table can make "read everything" meaningfully cheaper, since SQL Server would still have to touch every row.

**Why the second query improved so dramatically**: `IX_Sales_SoldAtUtc` (key: `SoldAtUtc`, included columns: `ProductName`, `Amount`) lets SQL Server seek directly to the date range instead of scanning the whole table, *and* answer the whole query from the index alone (no lookups back to the base table), because every column the query needs — `SoldAtUtc`, `ProductName`, `Amount` — is present in the index itself.

**A first attempt that also measured as useless, kept here because the reason is the real lesson**: the first index tried was `(ProductName, SoldAtUtc)` — leading with `ProductName`. It helped *neither* query: not the first (same reason as above — no `WHERE` clause to seek on), and not the second either, because a composite index can only be seeked on its *leading* column, and the second query filters on `SoldAtUtc`, not `ProductName`. Column order in a composite index isn't cosmetic — it determines which queries the index can actually serve.

Measured with `SET STATISTICS IO ON` against a disposable 300,000-row LocalDB database seeded specifically for this exercise (not this project's regular ~300-row demo data, which is too small for an index's effect to be visible at all) — not fabricated, not estimated.

**What's verified live vs. not**: all three `/api/sales-reporting/*` endpoints (trigger the ETL, read the materialized rollup, ad-hoc top-products query) were run against a live instance of this API with real seeded data and returned correct, sensible results, including a 400 for out-of-range `days`/`top` values. The execution-plan numbers above come from a real, disposable LocalDB database built just for that exercise, not this project's regular dev database. Not verified: behavior under genuinely concurrent production load (the isolation-level tests use two connections, not a realistic many-request scenario).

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
| POST | `/api/sales-reporting/rollup/run` | Manually trigger the ETL rollup now (normally runs on its own recurring schedule) |
| GET | `/api/sales-reporting/rollup` | Read the materialized `DailySalesSummaries` table (rank + running total per product per day) |
| GET | `/api/sales-reporting/top-products?days=7&top=3` | Ad-hoc window-function query: top N products by revenue, per day, over the last N days |

`CreateReportRequest` / `ScheduleReportRequest` take `reportType` (`DailySummary` or `WeeklySummary`) and `simulateFailuresBeforeSuccess` (0-3; 3 or more exhausts all attempts and ends in `Failed`).

## Tests

```bash
cd backend
dotnet test
```

6 tests (`Integration/`): normal completion, recovering after simulated failures, permanently failing after exhausting attempts, a scheduled (delayed) report, 404 for an unknown id, and list ordering. These run with the `Testing` environment — fully in-memory EF Core and Hangfire storage, real background processing and real retries, just not backed by SQL Server — and finish in a few seconds rather than sitting through realistic backoff delays.

6 more tests (`SqlServer/`) need a real, reachable SQL Server LocalDB instance — unlike every other test in this project, they can't run against the in-memory provider, because both `Database.SqlQuery<T>` (window functions/CTEs) and real transaction isolation-level behavior are relational-only. Each test migrates its own freshly named LocalDB database and drops it afterward, so they don't touch this project's regular dev database. These cover: the ETL rollup's `RANK`/running-`SUM` output against hand-checked expected values, the ETL being safe to re-run, the top-products window-function query (correct top-N filtering, correct date-window filtering), and the two isolation-level tests described above in "SQL depth."

The frontend has a couple of basic component tests (`npm test` from `frontend/`); the real verification for the UI was running it against the live backend and watching report status update across all four states.

## Tools, packages & software

**Software & runtime**

| Item | Version | Why it's used |
|---|---|---|
| .NET SDK / ASP.NET Core | `net10.0` | Builds and runs the Web API and Hangfire background server |
| SQL Server LocalDB | Local dev | Stores both report records and Hangfire's job/schedule tables |
| Node.js / npm | Local dev | Installs dependencies and runs the Angular dashboard |
| `dotnet-ef` (local tool) | `10.0.1` | Creates and applies database migrations for this repo only (see `dotnet-tools.json`) |

**Backend packages**

| Package | Version | Why it's used |
|---|---|---|
| `Hangfire.AspNetCore` | `1.8.25` | Runs background, delayed, and recurring jobs and hosts the `/hangfire` dashboard |
| `Hangfire.SqlServer` | `1.8.25` | Persists Hangfire jobs in SQL Server so queued work survives restarts |
| `Hangfire.InMemory` | `1.0.0` | Swaps in memory-backed job storage during the `Testing` environment |
| `Microsoft.EntityFrameworkCore.SqlServer` | `10.0.1` | Connects Entity Framework Core to SQL Server |
| `Microsoft.EntityFrameworkCore.InMemory` | `10.0.1` | Used by `Program.cs` in the `Testing` environment so tests need no SQL Server |
| `Microsoft.EntityFrameworkCore.Design` | `10.0.1` | Lets `dotnet-ef` generate migrations from our C# models |
| `Swashbuckle.AspNetCore` | `11.0.1` | Serves Swagger UI for enqueueing and inspecting reports |
| `System.Security.Cryptography.Pkcs` | `9.0.23` | Explicit version pin for cryptographic support needed by SQL Server libraries |

**Frontend packages (`frontend/`)**

| Package | Version | Why it's used |
|---|---|---|
| `@angular/*` (`common`, `compiler`, `core`, `forms`, `platform-browser`, `router`) | `^20.3.0` | Builds the live reports dashboard UI |
| `rxjs` | `~7.8.0` | Handles polling every 2 seconds and async HTTP responses in Angular |
| `zone.js` | `~0.15.0` | Drives Angular's automatic UI change detection |
| `tslib` | `^2.3.0` | Shared runtime helper functions generated by TypeScript |
| `@angular/cli`, `@angular/build`, `@angular/compiler-cli` | `^20.3.x` | Dev server, compiler, and production build tooling |
| `typescript` | `~5.9.2` | Type-safe frontend code |
| `jasmine-core`, `karma`, `karma-chrome-launcher`, `karma-coverage`, `karma-jasmine`, `karma-jasmine-html-reporter`, `@types/jasmine` | Standard Angular dev deps | Runs Angular component tests in Chrome with coverage |

**Backend testing packages**

| Package | Version | Why it's used |
|---|---|---|
| `xunit` | `2.9.3` | Runs integration tests covering normal, retried, failed, and scheduled jobs |
| `xunit.runner.visualstudio` | `3.1.4` | Lets `dotnet test` and Visual Studio discover and run xUnit tests |
| `Microsoft.NET.Test.Sdk` | `17.14.1` | Core test runner platform used by `dotnet test` |
| `Microsoft.AspNetCore.Mvc.Testing` | `10.0.1` | Boots the real API in the `Testing` environment |
| `Microsoft.EntityFrameworkCore.InMemory` | `10.0.1` | Replaces SQL Server during tests |
| `Hangfire.InMemory` | `1.0.0` | Runs real Hangfire job execution and retries without SQL Server |
| `coverlet.collector` | `6.0.4` | Collects code coverage data when running tests |
| `Microsoft.Data.SqlClient` | `6.1.1` (transitive) | `SqlServer/IsolationLevelDemoTests.cs` opens two real, independent connections directly - not referenced explicitly, pulled in via the `ReportJobs.Api` project reference's `Microsoft.EntityFrameworkCore.SqlServer` dependency |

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
      Etl/                 # SalesEtlService - the CTE/window-function rollup job
      Reporting/           # SalesQueryService - the ad-hoc window-function read query
      Models/
        Entities/
        Dtos/
    tests/ReportJobs.Tests/
      Integration/          # in-memory - no SQL Server needed
      SqlServer/            # needs real LocalDB - ETL, window-function query, isolation levels
  frontend/
    src/app/
      models/
      services/
      reports-dashboard/   # the one page: request a report, watch the history table update
```

## Next steps (not yet done)

Docker, automatic testing on every push (CI/CD), and putting this online with a live link — still to do for every project in the portfolio, see [ROADMAP.md](../ROADMAP.md).
