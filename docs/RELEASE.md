# Releasing, licensing and installing SchoolMS

## The licence generator (vendor only)

Licences are signed with an ECDSA P-256 **private key** that only you, the vendor, hold. SchoolMS contains the matching
**public key** (`src/SchoolMS.Licensing/Keys/public.pem`) and accepts only licences signed by that key.

Use the desktop app **SchoolMS License Generator** (`tools/SchoolMS.LicenseGen.Desktop`, WPF). Install it on your own PC
with `publish\SchoolMS-LicenseGenerator-Setup-<version>.exe` (see *Building the installers*), or run it from Visual Studio
by setting **SchoolMS.LicenseGen.Desktop** as the startup project. It is one self-contained exe: no .NET and no internet
needed. **Never give it, or your key, to a school.**

| Tab | What it does |
|---|---|
| Licences | Every licence you issued: search (school, contact, phone, city), expiring rows in amber and expired in red, **Renew / change…** (double-click), copy the licence or a WhatsApp message, save the `.lic`, **Build installer…**, export to CSV, delete |
| Issue / renew licence | School and contact, **modules** (package buttons Basic / Standard / Pro, or tick by hand = Custom), maximum students, issue date and expiry (1 month … 2 years), price and notes → **Issue licence** |
| Check a licence | Open, drag in or paste a licence to see its school, modules, dates and whether your key signed it |
| Signing key | Key ID, **Back up key…**, **Import key backup…**, **Make a new key**, the SchoolMS source folder and **Put my key into SchoolMS** |
| Build installer | A **trial installer** for any school, or an **installer for one school** with its licence inside (already activated). Builds SchoolMS with your key, obfuscates it and runs Inno Setup, with a live log |

Data folder: `%APPDATA%\SchoolMS License Generator` (the protected key, `licences.json` register, a copy of every `.lic`).
Back this folder up together with a key backup.

### Modules and packages

Always included (core): students, admissions, classes, fees (vouchers, collection, receipts, fee reports), staff list,
users, backups.

| Module | Key | Unlocks | Basic | Standard | Pro |
|---|---|---|---|---|---|
| Student attendance | `attendance` | marking, absentees, monthly register, attendance %, holidays | ✓ | ✓ | ✓ |
| Exams & result cards | `exams` | exam terms, papers, marks entry, results, positions, result cards | – | ✓ | ✓ |
| SMS to parents | `sms` | absentee and fee-reminder SMS, bulk SMS, templates | – | – | ✓ |
| Staff attendance & salaries | `payroll` | staff attendance, salary sheet, salary slips | – | – | ✓ |

The ticked modules are signed into the licence (`features`); its `edition` is the package name, or `Custom`. SchoolMS
takes away the permissions of every module the licence does not include, so its menu items, pages, buttons, downloads
and service calls are unavailable, and opening one shows "Not in your licence". Absentee SMS are not queued and the
outbox is not sent without `sms`. During the trial every module is on; without a genuine licence (read-only mode) every
module stays visible so the school can still view and print. Administration → Licence lists the modules. To preview a package in development, start
SchoolMS with `Licensing__DevModules=Basic` (or `Standard`, or e.g. `attendance,sms`).

### One-time: your key in SchoolMS

> The public key in the repository now is a **development key**. Its private key is not kept anywhere, so licences
> for real schools cannot be signed with it.

1. Open the generator. It creates your signing key on first start (protected for your Windows user, no passphrase).
2. **Signing key → Back up key…** to a USB drive. Without it you cannot renew licences; anyone with it can make them.
3. **Signing key** tab: choose the SchoolMS source folder. Installers made on the **Build installer** tab always contain
   your key. For builds from Visual Studio or PowerShell, also click **Put my key into SchoolMS** and commit
   `src/SchoolMS.Licensing/Keys/public.pem`.
4. On an installed school PC, **Administration → Licence** shows *Licence key ID*. It must match the generator's Key ID.

On a new PC: install the generator and **Import key backup…**.

## Trial and licences

A licence is **not tied to a computer** (like the POS licences): it is signed for a school, its modules, a student limit
and dates, and works in any SchoolMS built with your key. Without a licence SchoolMS runs a **15-day free trial** from
its first start (every module, no student limit; the start date is stored in the database), then goes read-only until a
licence is installed.

Two ways to deliver SchoolMS:

1. **Trial installer + licence file.** Give any school `SchoolMS-Setup-<version>.exe`. When they buy: **Issue / renew
   licence** → **Save .lic…** and **Copy WhatsApp message** → they choose the file under Administration → Licence and
   click Activate. It is stored as `C:\ProgramData\SchoolMS\data\license.lic`.
2. **Installer for one school.** Issue the licence, click **Build installer…**, and give them
   `SchoolMS-Setup-<version>-<school>.exe`. It installs SchoolMS already activated: nothing to send or paste.

Renewal: pick the school under **Licences** → **Renew / change…** (the new period continues from the old expiry) →
**Issue licence** → send the `.lic` (or build an updated installer with it inside; running it keeps all data).

### Command line (for scripts)

The console tool `tools/SchoolMS.LicenseGen` does the same. Run it with no arguments to see the commands. Without
`--key` it uses the desktop app's key and register (same Windows user):

```
licensegen issue --school "Iqra Public School" --expires 2027-12-31 --max-students 800 --package Standard
licensegen issue ... --modules attendance,exams,sms
licensegen verify --file iqra-public-school-2027-12-31.lic
```

### Licence rules

| Status | When | Effect |
|---|---|---|
| Trial | no licence, first 15 days (amber in the last 5) | normal, every module, banner with the last day |
| Valid | genuine, not expired | normal, the licence's modules |
| ExpiringSoon | 30 days or less left | warning banner |
| Expired | licence past its expiry date, or trial over | **read-only**: view and print only |
| Invalid | changed, signed with another key, or the clock turned back more than 2 days | **read-only** |

## Building the installers

The easiest way: the generator's **Build installer** tab (needs the .NET SDK and Inno Setup on your PC, and the
PostgreSQL 16 installer, chosen once). It always embeds your own key, so you do not even have to commit it first.

Or with PowerShell, as below. Both installers work **without internet** on the PC where they are installed: everything they need is packed inside.

| Installer | For | Contains |
|---|---|---|
| `publish\SchoolMS-Setup-<version>.exe` | schools | SchoolMS (with its own .NET runtime, obfuscated) + the PostgreSQL 16 installer |
| `publish\SchoolMS-LicenseGenerator-Setup-<version>.exe` | you only | the licence generator (with its own .NET runtime) |

One-time on your build PC: the .NET 11 SDK, [Inno Setup 6.3+](https://jrsoftware.org/isdl.php), and the PostgreSQL 16
Windows installer saved as `installer\redist\postgresql-16-windows-x64.exe` (see `installer\redist\README.md`). The build
stops with a clear message if that file is missing.

Then, from the repository root in PowerShell (this uses the key in `src/SchoolMS.Licensing/Keys/public.pem`; add your
key there first with "Put my key into SchoolMS"):

```
pwsh build\build-installers.ps1 -Version 1.0.0
```

Use `-SkipSchool` or `-SkipLicenseGen` to build only one of them.

What it runs: `build/publish.ps1` publishes `SchoolMS.Web` (Release, win-x64, self-contained, no PDBs), runs Obfuscar
(`build/obfuscar.xml`) on Domain, Application, Infrastructure and Licensing, and copies the obfuscated DLLs back. Public
names, properties, anonymous types and EF migrations are kept, because EF Core and Razor need them; if you add code that
finds a private member by name with reflection, mark that member `[Obfuscation(Exclude = true)]`. It refuses to continue
if any licence generator file is in the school release. Then `ISCC installer\setup.iss` builds the school installer,
and the generator is published as one exe and packed by `ISCC installer\licensegen.iss`.
`build/publish.sh` does the obfuscated publish on Linux so it can be smoke-tested there.

## What the installer does

- Program files: `C:\Program Files\SchoolMS`. Data: `C:\ProgramData\SchoolMS` (`data` with uploads and the licence,
  `backups`, `logs`, and `config` with `appsettings.Local.json`, readable only by Administrators and SYSTEM).
- No PostgreSQL on the PC: installs it silently with a random superuser password (saved in `config\postgres-superuser.txt`)
  and sets `listen_addresses = 'localhost'`. PostgreSQL already there: asks once for the `postgres` password.
- Creates the `schoolms` login (random password, CREATEDB so a restore can swap databases) and the `schoolms` database,
  runs migrations, registers the `SchoolMS` Windows service (delayed auto-start, restarts on failure), opens TCP 5080 in
  the firewall for private/domain networks, and adds a desktop shortcut to `http://localhost:5080`.
  Other PCs on the LAN use `http://<this-pc-name>:5080`.
- Upgrade: stops the service, backs up the database with the old version (`SchoolMS.Web.exe --backup`), replaces the
  files, migrates (`--migrate`) and starts the service. If the backup fails, nothing is changed.
- Uninstall: removes the service, firewall rule and program files. The data folder and the database stay unless the
  person ticks the option to delete the data folder.

## Backups

A backup (`pg_dump`, custom format) is taken daily, and the last 30 are kept in `C:\ProgramData\SchoolMS\backups`.
An optional second folder (e.g. a USB drive) gets a copy of each backup. You can set it under
Administration → Backups, where you can also back up now, download, or restore. A restore always takes a safety backup
first. It loads the backup into a new database and switches to it only if that load succeeded.
