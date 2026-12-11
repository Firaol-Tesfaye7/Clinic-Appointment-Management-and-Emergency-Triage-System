# FLIY Clinic — Clinic Appointment Management and Emergency Triage System

ASP.NET Core MVC (.NET 10), Entity Framework Core, SQL Server, ASP.NET Core Identity, SignalR.
Roles: **Patient, Receptionist, Triage Nurse, Doctor, Admin**. See `Docs/FINAL_REPORT.md` for the architecture,
role-permission matrix, workflows, test report and known limitations.

## Requirements
- .NET 10 SDK
- SQL Server (2019+ or Azure SQL / LocalDB for development)
- An SMTP account (email verification / password reset). Without it, registration verification cannot be completed.

## Configuration (no secrets are stored in the repository)
Set these as environment variables, user-secrets, or in your secret store — see `.env.production.example` for the full list:

| Key | Purpose |
|---|---|
| `ConnectionStrings__DefaultConnection` | SQL Server connection string |
| `EmailVerification__HashSecret` | 64+ random characters |
| `Email__Host/Port/Username/Password/From` | SMTP |
| `Bootstrap__AdminEmail`, `Bootstrap__AdminPassword` | **first start only**: creates the first administrator when none exists. Remove afterwards. |
| `Storage__PaymentEvidencePath`, `DataProtection__KeysPath` | persistent folders outside the web root |
| `AllowedHosts` | your real host name (shipped value is `localhost`, fail-closed) |

Development example:
```bash
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=(localdb)\\MSSQLLocalDB;Database=FliyClinic;Trusted_Connection=True;TrustServerCertificate=True"
dotnet user-secrets set "Bootstrap:AdminEmail" "admin@example.org"
dotnet user-secrets set "Bootstrap:AdminPassword" "<strong one-time password>"
```

## Database setup
Pick one:

1. **EF Core migrations** (recommended): `dotnet tool install --global dotnet-ef` then `dotnet ef database update`.
   Or set `Database__ApplyMigrationsOnStartup=true` for the first start.
2. **SQL scripts** (reviewable, idempotent), in `Docs/sql/`:
   - new database: `full_schema_idempotent.sql`
   - existing database already at `ClinicHardening`: `upgrade_to_ConsultationRecords_idempotent.sql`
     (purely additive: two new tables + indexes; no existing table or row is touched).

**Back up the database before upgrading.** The new migration only creates tables, and its `Down()` only drops those two tables.

## Run
```bash
dotnet run          # http://localhost:5237 (https://localhost:7225 with the https profile)
```
Sign in with the bootstrap administrator, then create departments, services, fees, doctors, nurses and receptionists in the Admin area.

## Tests
```bash
dotnet run --project tests/ClinicTests
```
A self-contained runner (no NuGet test framework). It exercises the real MVC authorization pipeline for every
controller action × every role, plus business rules and query translation. Results of the last run are in `Docs/test-results/`.
Tests that need a real SQL Server are **not** included — see "Remaining limitations" in the report.
