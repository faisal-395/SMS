# Releasing, licensing and installing SchoolMS

## The licence generator (vendor only)

Licences are signed with an ECDSA P-256 **private key** that only you, the vendor, hold. SchoolMS contains the matching
**public key** (`src/SchoolMS.Licensing/Keys/public.pem`) and accepts only licences signed by that key.

Use the desktop app **SchoolMS License Generator** (`tools/SchoolMS.LicenseGen.Desktop`). Install it on your own PC with
`publish\SchoolMS-LicenseGenerator-Setup-<version>.exe` (see *Building the installers*), or run it from Visual Studio by
setting **SchoolMS.LicenseGen.Desktop** as the startup project. It is one self-contained exe: no .NET and no internet needed.
**Never give it, or your private key, to a school.**

The window has four tabs:

| Tab | What it does |
|---|---|
| Issue licence | School name, machine ID, edition, maximum students, dates → **Generate licence…** saves a `.lic` file |
| Check a licence | Open or drag in a `.lic` file to see its contents, days left, and whether your key signed it |
| Issued licences | Every licence you issued (search, **Renew selected…**, **Open in Excel**) |
| Signing key | Create your key (first time) or choose your key file; shows the public key and its **Key ID** |

Settings and the list of issued licences are kept in `%APPDATA%\SchoolMS License Generator`. The private key stays
wherever you saved it; the app only remembers its path.

### One-time: create your key pair

> The public key in the repository now is a **development key**. Its private key is not kept anywhere, so licences
> for real schools cannot be signed with it. Before the first real release, create your own pair:

1. Open the generator → **Signing key** → **Create a new key…** and save `schoolms-private.pem` in a private folder
   (not inside the source code; the app refuses that). It also writes `public.pem` next to it.
2. Back up the private key (e.g. an encrypted USB drive). Without it you cannot renew any school's licence, and a new
   key pair invalidates every licence issued with the old one.
3. Copy `public.pem` over `src/SchoolMS.Licensing/Keys/public.pem`, commit it, and rebuild the installers.
4. On an installed school PC, **Administration → Licence** shows *Licence key ID*. It must match the Key ID in the generator.

Commit only `public.pem` (`.gitignore` ignores every other `.pem`).

## Issuing a licence

1. The school installs SchoolMS. The Activation page (or Administration → Licence) shows the **computer ID**, e.g.
   `7K2M-QX9D-4HTR-B8NW`. They send it to you.
2. In the generator, **Issue licence**: type the school name, paste the computer ID, set maximum students and the
   expiry date (**+1 year** / **+2 years**), and click **Generate licence…**. For a renewal, pick the school under
   **Issued licences** and click **Renew selected…**: the form is filled in with the next period.
3. Send the `.lic` file. The school chooses it on the Activation page (first run) or under
   Administration → Licence (renewal). It is stored as `C:\ProgramData\SchoolMS\data\license.lic`.

### Command line (for scripts)

The console tool `tools/SchoolMS.LicenseGen` does the same. Run it with no arguments to see the commands:

```
licensegen keygen --private D:\keys\schoolms-private.pem --public public.pem
licensegen issue --school "Iqra Public School" --machine 7K2M-QX9D-4HTR-B8NW --expires 2027-12-31 --max-students 800 --key D:\keys\schoolms-private.pem
licensegen verify --file iqra-public-school-2027-12-31.lic
```

### Licence rules

| Status | When | Effect |
|---|---|---|
| Valid | genuine, this computer, not expired | normal |
| ExpiringSoon | 30 days or less left | warning banner |
| Expired | past the expiry date | **read-only**: view and print only |
| Invalid | missing, changed, other computer, or the clock turned back more than 2 days | **read-only** |

The computer ID is a SHA-256 of the motherboard serial, the system disk serial and the Windows machine GUID. Replacing
the motherboard or the system disk, or reinstalling Windows, changes it: issue a new licence for the new ID.

## Building the installers

Both installers work **without internet** on the PC where they are installed: everything they need is packed inside.

| Installer | For | Contains |
|---|---|---|
| `publish\SchoolMS-Setup-<version>.exe` | schools | SchoolMS (with its own .NET runtime, obfuscated) + the PostgreSQL 16 installer |
| `publish\SchoolMS-LicenseGenerator-Setup-<version>.exe` | you only | the licence generator (with its own .NET runtime) |

One-time on your build PC: the .NET 11 SDK, [Inno Setup 6.3+](https://jrsoftware.org/isdl.php), and the PostgreSQL 16
Windows installer saved as `installer\redist\postgresql-16-windows-x64.exe` (see `installer\redist\README.md`). The build
stops with a clear message if that file is missing.

Then, from the repository root in PowerShell:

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
