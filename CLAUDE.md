# CLAUDE.md — SchoolMS

School management system for private schools in Pakistan. Runs **offline on a school's own PC** (LAN, browser access) and is designed so the same codebase can later be hosted in the cloud for many schools.

Read `PLAN.md` for the phased task list. Work on **one phase at a time**, in order, and tick tasks off (`- [x]`) as you finish them.

## Tech stack (do not change without asking)

| Concern | Choice |
|---|---|
| Runtime | .NET 10 (LTS), C# |
| Web/UI | ASP.NET Core **Blazor Web App**, Interactive **Server** render mode |
| UI components | MudBlazor |
| Database | PostgreSQL 16+ via EF Core 10 + Npgsql |
| Auth | ASP.NET Core Identity, cookie auth, role + permission policies |
| Validation | FluentValidation |
| PDF | QuestPDF (vouchers, receipts, result cards, certificates) |
| Excel import/export | ClosedXML |
| Logging | Serilog → rolling files in `logs/` |
| Hosting | Kestrel as a **Windows Service** (`Microsoft.Extensions.Hosting.WindowsServices`) |
| Tests | xUnit + FluentAssertions; Testcontainers or a local test DB for integration tests |
| Obfuscation | Obfuscar (release builds only) |
| Installer | Inno Setup |

Don't add any other NuGet package without first asking and saying why.

## Solution layout

```
SchoolMS.sln
src/
  SchoolMS.Domain/          Entities, enums, value objects. No dependencies.
  SchoolMS.Application/     Services, DTOs, validators, business rules (fees, results, promotion).
  SchoolMS.Infrastructure/  DbContext, EF configs, migrations, PDF, SMS, backup, Excel.
  SchoolMS.Licensing/       License model + verification (PUBLIC key only).
  SchoolMS.Web/             Blazor app, Program.cs, pages, layouts, auth.
tools/
  SchoolMS.LicenseGen/      Console app that SIGNS licenses (private key). NEVER shipped to schools.
tests/
  SchoolMS.Tests/
installer/
  setup.iss
```

Dependencies point inward: Web → Application → Domain; Infrastructure → Application/Domain. Business rules live in **Application**, never in Razor components.

## Core conventions

### Entities
- Every entity inherits `BaseEntity`: `Guid Id` (use `Guid.CreateVersion7()`), `Guid SchoolId`, `DateTime CreatedAt`, `string? CreatedBy`, `DateTime? UpdatedAt`, `string? UpdatedBy`, `bool IsDeleted`.
- **Multi-school ready:** every query is scoped by `SchoolId` through an EF Core global query filter backed by an `ICurrentSchool` service. On-prem installs have exactly one school row. Never bypass the filter except in explicit admin or vendor code.
- Soft delete only (`IsDeleted`), enforced by the global filter.
- Money: `decimal` mapped to `numeric(12,2)`. Currency is PKR; display as `Rs 12,500`.
- Dates: `DateOnly` for calendar dates (DOB, attendance date, due date) and `DateTime` in UTC for timestamps. Show times in `Asia/Karachi`.
- Use snake_case table and column names (`UseSnakeCaseNamingConvention`).

### Blazor Server gotchas
- **Never inject `AppDbContext` directly into components.** Use `IDbContextFactory<AppDbContext>`, or call Application services that create short-lived contexts. A long-lived context in a circuit causes concurrency bugs.
- Keep components thin and put the logic in Application services.
- Use MudBlazor `MudDataGrid` with server-side paging for any list that can grow (students, vouchers, payments).

### Auth and permissions
- Roles: `Admin`, `Principal`, `Accountant`, `Teacher`. Also `Vendor`, a hidden role for support access.
- Check permissions with policies (e.g. `Permissions.Fees.Collect`), not role names scattered in pages.
- Teachers only see the sections and subjects assigned to them.

### Auditing
- A SaveChanges interceptor writes `AuditLog` rows (user, entity, action, old/new JSON) for every change to fee, payment, marks and student tables.
- Payments are never hard-deleted or edited. They can only be **reversed**, with a reason, by Admin or Principal.

### Licensing hooks
- `ILicenseService` exposes `Status` (Valid, ExpiringSoon, Expired, Invalid) and `MaxStudents`.
- When the license is Expired or Invalid, the app goes **read-only**: a SaveChanges interceptor throws `LicenseReadOnlyException`, and the UI shows a banner. Never lock users out of viewing or printing their data.
- **Never commit the private key.** `tools/SchoolMS.LicenseGen` reads it from a path outside the repo.

### Offline-first
- The app must work 100% without internet. Anything that needs internet (SMS API, update checks) goes through a **queue/outbox table** and a background `IHostedService` that sends when a connection is available.
- No CDN links. All CSS, JS and fonts are bundled locally.

### Printing
- All printable documents are QuestPDF documents in `Infrastructure/Pdf/`, one class per document.
- They use the school's name, logo, address and phone from the School profile.
- Fee vouchers are A4 with **3 copies** (Bank / School / Student).

## Commands

```bash
dotnet build
dotnet test
dotnet ef migrations add <Name> -p src/SchoolMS.Infrastructure -s src/SchoolMS.Web
dotnet ef database update -p src/SchoolMS.Infrastructure -s src/SchoolMS.Web
dotnet run --project src/SchoolMS.Web
```

Connection string comes from `appsettings.json` → `ConnectionStrings:Default`, overridable by environment variable. Dev default: `Host=localhost;Database=schoolms_dev;Username=postgres;Password=postgres`.

## Working rules for Claude Code

1. Finish a task, then run `dotnet build` and `dotnet test`. Fix all errors and warnings before moving on.
2. Give migrations descriptive names (`AddFeeVouchers`, not `Update1`). Don't edit a migration that has already been applied; add a new one.
3. Write unit tests for every business rule in Application, especially fee calculation, arrears, fines, discounts, grades, positions and promotion.
4. Seed realistic dev data (one school, one session, classes Playgroup–10, about 50 students with Pakistani names, staff, fee structure) through a `DevSeeder` that runs only in Development.
5. If a requirement is unclear or a schema change goes beyond PLAN.md, **stop and ask**. Don't guess.
6. Keep the UI in English, but use resource-friendly strings (no hard-coded text deep in logic) so Urdu can be added later.
7. Don't over-engineer: no CQRS/MediatR, no microservices, no generic repository on top of EF.
