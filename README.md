# SchoolMS

School management system for private schools in Pakistan. It runs offline on the school's own PC, and other PCs on the LAN use it through a browser.

See `CLAUDE.md` for the stack and conventions, and `PLAN.md` for the build plan and progress.

## Requirements

- .NET SDK 11 (`global.json` pins 11.0.100 and accepts later feature bands)
- PostgreSQL 16+ (dev default: `Host=localhost;Database=schoolms_dev;Username=postgres;Password=postgres`)
- `dotnet tool install -g dotnet-ef`

## Run

```bash
dotnet run --project src/SchoolMS.Web
```

Then open http://localhost:5080. The console shows one line and any warnings; full logs are in `src/SchoolMS.Web/logs/` (`schoolms-<date>.log`). To see everything in the console as well, set `Logging__ConsoleLevel=Information`. Other PCs on the LAN use `http://<this-pc-ip>:5080`.

In **Development** the `DevSeeder` creates a sample school the first time. You can log in as `admin`, `principal` or `accountant`, all with the password `admin123`. Teacher logins are listed in the log after seeding.
To try the first-run wizard instead, start with an empty database and `DevSeed=false`:

```bash
DevSeed=false ConnectionStrings__Default="Host=localhost;Database=schoolms_wizard;Username=postgres;Password=postgres" dotnet run --project src/SchoolMS.Web
```

## Licence generator (vendor only)

`tools/SchoolMS.LicenseGen.Desktop` is a Windows (WPF) app: pick a package (Basic / Standard / Pro) or tick modules (attendance, exams, SMS, payroll), issue and renew `.lic` files, keep a register of schools, and build school installers (a 15-day trial, or one school's licence inside). In Visual Studio set it as the startup project, or build its installer with `pwsh build\build-installers.ps1 -SkipSchool`. To preview a package in SchoolMS during development, set `Licensing__DevModules=Basic`. See `docs/RELEASE.md`.

## Installers

`pwsh build\build-installers.ps1` builds the school installer and the licence generator installer into `publish\`. Both install without internet. See `docs/RELEASE.md`.

## Tests

```bash
dotnet test
```

The integration tests create and drop a temporary PostgreSQL database. Set `SCHOOLMS_TEST_DB` to a server connection string if yours isn't the local default.

## Configuration

| Key | Default | Meaning |
|---|---|---|
| `ConnectionStrings:Default` | local dev DB | PostgreSQL connection |
| `Urls` | `http://0.0.0.0:5080` | Kestrel listen address (LAN) |
| `Storage:DataRoot` | content root | Folder for `data/` (uploads, licence, keys), `logs/`, `backups/` |
| `Logging:ConsoleLevel` | `Warning` | Lowest level shown in the console (the log files always get everything) |
