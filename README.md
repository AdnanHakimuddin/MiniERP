# MiniERP

[![CI](https://github.com/AdnanHakimuddin/MiniERP/actions/workflows/ci.yml/badge.svg)](https://github.com/AdnanHakimuddin/MiniERP/actions/workflows/ci.yml)

A compact **ERP back-end** built to show enterprise accounting skills in a clean, testable .NET 8 codebase:
**General Ledger, Accounts Payable and Accounts Receivable** with double-entry bookkeeping, automatic posting
rules, aging reports and a full audit trail.

> All data is fictional. The vendors, customers, e-mail addresses (`example.com`) and passwords in the seed
> data are made up for demonstration. No real company, client or secret is used anywhere in this repository.

## Features

| Module | What it does |
| --- | --- |
| **Chart of Accounts** | CRUD, five account types (Asset, Liability, Equity, Revenue, Expense), activate/deactivate, delete only when unused |
| **General Ledger** | Double-entry journal entries; **any entry where debits != credits is rejected**; account ledger with running balance; trial balance (v1 flat, v2 grouped by type) |
| **Payables** | Vendors, bills, payments; status `Draft -> Approved -> Paid`, derived `Overdue`; aging report (0-30, 31-60, 61-90, 90+) |
| **Receivables** | Customers, invoices, receipts; same statuses; aging report |
| **Posting rules** | Approving a bill/invoice and recording a payment/receipt creates the correct journal entry in the same transaction |
| **Audit log** | Who changed what and when (old and new values), written automatically on every save; secrets are redacted |
| **Security** | JWT access tokens, rotating refresh tokens (only hashes stored), roles `Admin`, `Accountant`, `Viewer` |
| **API quality** | URL versioning (v1/v2), Swagger with JWT and XML docs, FluentValidation, RFC 7807 problem details, pagination/filter/sort on lists, health check |

### Posting rules

| Event | Debit | Credit |
| --- | --- | --- |
| Bill approved | Expense (bill's expense account, default `5000`) | Accounts Payable `2000` |
| Bill payment | Accounts Payable `2000` | Cash `1000` |
| Invoice approved | Accounts Receivable `1100` | Revenue (invoice's revenue account, default `4000`) |
| Receipt | Cash `1000` | Accounts Receivable `1100` |

## Architecture

```mermaid
flowchart LR
    Client([Client / Swagger UI]) -->|HTTP + JWT| Api

    subgraph Api["MiniERP.Api"]
        MW[Exception middleware<br/>RFC 7807] --> Ctl[Controllers v1 / v2]
        Ctl --> VF[Validation filter<br/>FluentValidation]
    end

    subgraph App["MiniERP.Application"]
        Svc[Services<br/>Accounts, Journal, Payables,<br/>Receivables, Auth, Audit]
        Post[Posting rules]
        Abs[[IRepository / IUnitOfWork]]
    end

    subgraph Dom["MiniERP.Domain"]
        Ent[Entities and invariants<br/>JournalEntry, Bill, Invoice...]
        Age[Aging calculator]
    end

    subgraph Inf["MiniERP.Infrastructure"]
        Repo[Repositories + Unit of Work]
        Ctx[EF Core DbContext<br/>audit on SaveChanges]
        Sec[JWT + PBKDF2]
        Seed[Seed data]
    end

    DB[(SQL Server<br/>SQLite in tests)]

    Ctl --> Svc
    Svc --> Post --> Ent
    Svc --> Abs
    Repo -.implements.-> Abs
    Repo --> Ctx --> DB
    App --> Dom
    Inf --> App
```

Dependencies point inward: **Domain** has no dependencies, **Application** depends on Domain only,
**Infrastructure** and **Api** depend on Application. Business rules (balanced entries, status transitions)
live in the Domain so they hold no matter which entry point is used.

## Tech stack

| Concern | Choice |
| --- | --- |
| Runtime | .NET 8, C# 12, ASP.NET Core Web API (controllers) |
| Data | Entity Framework Core 8, SQL Server (SQLite for tests) |
| Auth | JWT bearer + refresh tokens, role-based authorization |
| Versioning / docs | Asp.Versioning (URL segment), Swashbuckle (Swagger UI, XML comments, JWT) |
| Validation / mapping | FluentValidation, AutoMapper |
| Logging | Serilog (console + rolling file) |
| Tests | xUnit, FluentAssertions, Moq, `WebApplicationFactory`, bash/curl smoke test |
| Packaging | Docker, docker-compose (API + SQL Server) |
| CI | GitHub Actions (restore, build, test, upload coverage) |

## Project layout

```
src/
  MiniERP.Domain/          entities, enums, domain exceptions, aging calculator
  MiniERP.Application/     DTOs, validators, services, posting rules, abstractions
  MiniERP.Infrastructure/  EF Core, repositories, unit of work, security, seed data
  MiniERP.Api/             controllers (v1/v2), middleware, Swagger, Program.cs
tests/
  MiniERP.UnitTests/       domain, service, audit, auth, validator and seed tests (SQLite + Moq)
  MiniERP.IntegrationTests/ full HTTP pipeline tests with WebApplicationFactory
```

## How to run

### Configuration (environment variables)

No secrets are stored in the repo. `appsettings.Development.json` only contains placeholders.

| Variable | Purpose | Example |
| --- | --- | --- |
| `Jwt__Secret` | **Required.** JWT signing key, at least 32 characters | `openssl rand -base64 48` |
| `ConnectionStrings__Default` | Database connection string | see below |
| `Database__Provider` | `SqlServer` (default) or `Sqlite` | `SqlServer` |
| `Seed__Enabled` | Load the demo data on start-up | `true` |
| `Swagger__Enabled` | Expose Swagger outside Development | `true` |
| `SA_PASSWORD` | SQL Server `sa` password (docker-compose only) | strong password |
| `AutoMapper__LicenseKey` | Optional. AutoMapper 15+ logs a licence notice without a key (free community keys exist) | key from luckypennysoftware.com |

The API refuses to start while `Jwt__Secret` is missing or still the `CHANGE_ME...` placeholder.

### Docker (API + SQL Server)

```bash
cp .env.example .env        # then edit SA_PASSWORD and JWT_SECRET
docker compose up --build
```

Swagger UI: <http://localhost:8080/swagger> - health check: <http://localhost:8080/health>.

### Local (.NET 8 SDK)

The Development profile uses SQL Server LocalDB (Windows) without any password:

```powershell
# PowerShell
$env:Jwt__Secret = "replace-with-a-long-random-string-of-at-least-32-chars"
dotnet run --project src/MiniERP.Api
```

```bash
# bash, using SQLite so no SQL Server is needed
export Jwt__Secret="replace-with-a-long-random-string-of-at-least-32-chars"
export Database__Provider=Sqlite
export ConnectionStrings__Default="Data Source=minierp.db"
dotnet run --project src/MiniERP.Api
```

Then open <http://localhost:5080/swagger> (default launch profile).

## How to run the tests

```bash
dotnet test                                   # everything
dotnet test tests/MiniERP.UnitTests           # fast, no web host
dotnet test --collect:"XPlat Code Coverage"   # with coverage (as in CI)
```

```bash
dotnet run --project tests/MiniERP.CoreChecks    # 71 dependency-free checks of the core rules, needs only the SDK
```

`MiniERP.CoreChecks` compiles the domain rules, posting rules, aging and paging code directly (no NuGet
packages), so it is a quick smoke test; the xUnit suites cover the rest.

Every push runs in GitHub Actions: a vulnerable-package gate, build, **71 core checks, 171 unit tests,
24 integration tests**, then a **Docker job** that starts the API with a real SQL Server via
`docker compose` and runs `scripts/smoke-test.sh` (31 end-to-end HTTP checks: auth, roles, 400/401/403/404/409/422,
journal posting, bill and invoice lifecycles, aging, v1/v2 trial balance, audit log). You can run the same smoke
test locally against `docker compose up`: `./scripts/smoke-test.sh http://localhost:8080`.

Highlights:

* **Double-entry rules** - balanced/unbalanced entries (including one-cent differences), negative amounts, both-sides lines, rounding, single-line entries, and rejection through the API with nothing persisted.
* **Aging reports** - every bucket boundary (0, 30, 31, 60, 61, 90, 91 days), not-yet-due items, partial payments, paid/draft exclusion, per-party grouping, totals, changing the as-of date, and reconciliation of the aging total with the AP/AR control account.
* **Posting rules** - each document produces the right debit/credit accounts and a balanced entry; failures post nothing.
* **Audit, auth, validation, seed data** - redaction of password hashes, refresh-token rotation and reuse, validators, 20 seeded transactions that balance and reconcile.
* **Integration** - JWT flows, role enforcement (401/403), problem-details responses (400/404/409/422), v1 vs v2 trial balance, pagination/sorting, full bill and invoice lifecycles.

## Sample credentials (demo data only)

Loaded when `Seed__Enabled=true`. These are fictional demo logins for a local database.

| Username | Password | Role |
| --- | --- | --- |
| `admin` | `Admin#Demo123` | Admin (everything, user registration, audit log, delete) |
| `accountant` | `Account#Demo123` | Accountant (create/approve/pay, read) |
| `viewer` | `Viewer#Demo123` | Viewer (read only) |

Seed data: 12 accounts, 3 vendors (Alder Stationery Ltd, Bluepeak Logistics, Cedar Cloud Hosting),
3 customers (Dunmore Retail Group, Eastfield Clinics, Fairway Studios) and 20 transactions
(6 bills, 6 invoices, 4 payments, 2 receipts, 2 manual journals) dated relative to the day the database is created,
so the aging reports always show amounts in several buckets.

## API usage examples

```bash
BASE=http://localhost:8080/api/v1      # or http://localhost:5080 when running locally

# 1. Log in and keep the token
TOKEN=$(curl -s $BASE/auth/login -H "Content-Type: application/json" \
  -d '{"username":"accountant","password":"Account#Demo123"}' | jq -r .accessToken)

# 2. List revenue accounts (filter + sort + paging)
curl -s "$BASE/accounts?type=Revenue&sortBy=code&page=1&pageSize=10" -H "Authorization: Bearer $TOKEN"

# 3. Post a balanced journal entry (use account ids from step 2 / GET /accounts)
curl -s $BASE/journal-entries -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" -d '{
  "date": "2026-06-01",
  "description": "Owner investment",
  "lines": [
    {"accountId": "<cash-account-id>",   "debit": 5000.00, "credit": 0},
    {"accountId": "<equity-account-id>", "debit": 0, "credit": 5000.00}
  ]}'
# An unbalanced entry (debits != credits) returns 422 application/problem+json and saves nothing.

# 4. Bill lifecycle: create -> approve (posts Dr Expense / Cr AP) -> pay (posts Dr AP / Cr Cash)
BILL=$(curl -s $BASE/bills -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{"vendorId":"<vendor-id>","number":"DEMO-1","amount":800.00,"issueDate":"2026-05-01","dueDate":"2026-05-31"}' | jq -r .id)
curl -s -X POST $BASE/bills/$BILL/approve -H "Authorization: Bearer $TOKEN"
curl -s -X POST $BASE/bills/$BILL/payments -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{"date":"2026-06-01","amount":300.00,"reference":"TRF-1"}'

# 5. Aging reports
curl -s $BASE/payables/aging     -H "Authorization: Bearer $TOKEN"
curl -s $BASE/receivables/aging?asOf=2026-12-31 -H "Authorization: Bearer $TOKEN"

# 6. Trial balance: v1 (flat) vs v2 (grouped by account type, with difference)
curl -s http://localhost:8080/api/v1/ledger/trial-balance -H "Authorization: Bearer $TOKEN"
curl -s http://localhost:8080/api/v2/ledger/trial-balance -H "Authorization: Bearer $TOKEN"

# 7. Refresh the token (the old refresh token stops working)
curl -s $BASE/auth/refresh -H "Content-Type: application/json" -d '{"refreshToken":"<refresh-token>"}'

# 8. Audit log (Admin only)
curl -s "$BASE/audit-logs?entityName=Bill&pageSize=5" -H "Authorization: Bearer $ADMIN_TOKEN"
```

### Endpoint summary

| Area | Endpoints |
| --- | --- |
| Auth | `POST /auth/login`, `/auth/refresh`, `/auth/revoke`, `/auth/register` (Admin) |
| Accounts | `GET/POST /accounts`, `GET/PUT/DELETE /accounts/{id}` |
| Ledger | `GET/POST /journal-entries`, `GET /journal-entries/{id}`, `GET /ledger/accounts/{id}`, `GET /ledger/trial-balance` (**differs in v1 and v2**) |
| Payables | `/vendors`, `/bills`, `POST /bills/{id}/approve`, `POST/GET /bills/{id}/payments`, `GET /payables/aging` |
| Receivables | `/customers`, `/invoices`, `POST /invoices/{id}/approve`, `POST/GET /invoices/{id}/receipts`, `GET /receivables/aging` |
| Audit | `GET /audit-logs` (Admin) |

## Design decisions and trade-offs

* **Invariants live in the domain.** `JournalEntry` has a private constructor and a single factory method that enforces "at least two lines, no negative amounts, one side per line, debits == credits". The validator deliberately does *not* duplicate the balance rule, so posting rules, the seeder and the API cannot create an unbalanced entry.
* **Posting is atomic.** Approving a bill changes its status and stages the journal entry on the unit of work; one `SaveChanges` commits both or neither.
* **Overdue is derived, not stored.** It depends on today's date, so storing it would need a background job and could go stale. It is computed from `Approved` + due date, and the list filter translates it into a date predicate.
* **Aging is by days past due.** Buckets are 0-30, 31-60, 61-90 and 90+ days after the due date; items not yet due fall into the first bucket, so the four buckets always add up to the control account balance (this is asserted in tests).
* **Repository + Unit of Work over EF.** It keeps the Application layer free of EF types and easy to mock, at the price of a thin abstraction over something EF already provides. Includes are string paths and filters are expression lists, which keeps the interface small.
* **Audit trail in `SaveChanges`.** One place captures every change, with user and timestamp, so no service can forget it. Journal lines are skipped (the entry is audited) and password/token hashes are redacted.
* **Refresh tokens are rotated and stored hashed.** A leaked database does not leak usable tokens. Reuse of a rotated token is rejected; it does not yet revoke the whole token family (see below).
* **SQLite for tests.** Fast and isolated, but it has no `decimal`, so for SQLite only, money columns are mapped to `double`. Production uses `DECIMAL(18,2)`. Tests therefore catch logic errors, not SQL Server-specific behaviour.
* **`EnsureCreated` instead of migrations.** Fine for a demo that seeds itself; a real system needs EF migrations (listed below).
* **Single currency, no periods.** Kept out of scope to keep the accounting model easy to follow.
* **Entry numbers** are `JE-yyyyMMdd-` plus six hex characters of the entry id, unique by index; a sequence table would give gap-free numbers.

## What I would add next

* EF Core **migrations** and a migration step in CI; run the xUnit integration suite against SQL Server too (today only the smoke test does).
* **Reversing/correcting entries** and period close (lock posted periods) instead of editing history.
* Refresh-token **family revocation** on reuse, account lockout and password change/reset flows.
* **Idempotency keys** on posting endpoints and optimistic concurrency (`rowversion`) on bills and invoices.
* Multi-currency with exchange-rate revaluation, tax codes, credit notes and bill/invoice line items.
* Bank reconciliation, financial statements (P&L, balance sheet), CSV/Excel export.
* `CancellationToken` support end to end, OpenTelemetry tracing and health checks for the database.
* Background job to flag overdue documents and send reminders.

## License

[MIT](LICENSE)
