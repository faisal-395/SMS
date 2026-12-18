# Releasing, licensing and installing SchoolMS

## One-time: the licence key pair

Licences are signed with an ECDSA P-256 **private key** that only the vendor holds. The app contains the matching
**public key** (`src/SchoolMS.Licensing/Keys/public.pem`).

> The public key in the repository now is a **development key**. Its private key is not kept anywhere, so licences
> for real schools cannot be signed with it. Before the first real release, generate your own pair:

```
dotnet run --project tools/SchoolMS.LicenseGen -- keygen --private D:\secure\schoolms-private.pem --public src/SchoolMS.Licensing/Keys/public.pem
```

- The tool refuses to write the private key inside a git repository. Keep it on an encrypted drive and back it up:
  without it you cannot renew any school's licence, and a new key pair invalidates every licence issued with the old one.
- Commit only `public.pem` (`.gitignore` ignores every other `.pem`).
- Never ship `licensegen` to schools (the release script checks it is not in the output).

## Issuing a licence

1. The school installs SchoolMS. The Activation page shows the **computer ID**, e.g. `7K2M-QX9D-4HTR-B8NW`.
2. Issue the licence:

   ```
   dotnet run --project tools/SchoolMS.LicenseGen -- --school "Iqra Public School" --machine 7K2M-QX9D-4HTR-B8NW --expires 2027-12-31 --max-students 800 --key D:\secure\schoolms-private.pem
   ```

   Optional: `--edition Standard`, `--features sms,payroll`, `--out iqra.lic`. Check a file with
   `licensegen verify --file iqra.lic --public src/SchoolMS.Licensing/Keys/public.pem`.
3. Send the `.lic` file. The school chooses it on the Activation page (first run) or under
   Administration → Licence (renewal). It is stored as `C:\ProgramData\SchoolMS\data\license.lic`.

### Licence rules

| Status | When | Effect |
|---|---|---|
| Valid | genuine, this computer, not expired | normal |
| ExpiringSoon | 30 days or less left | warning banner |
| Expired | past the expiry date | **read-only**: view and print only |
| Invalid | missing, changed, other computer, or the clock turned back more than 2 days | **read-only** |

The computer ID is a SHA-256 of the motherboard serial, the system disk serial and the Windows machine GUID. Replacing
the motherboard or the system disk, or reinstalling Windows, changes it: issue a new licence for the new ID.

## Building a release

On Windows, from the repository root:

```
pwsh build/publish.ps1
ISCC installer\setup.iss /DAppVersion=1.0.0
```

`publish.ps1` publishes `SchoolMS.Web` (Release, win-x64, self-contained, no PDBs), runs Obfuscar (`build/obfuscar.xml`)
on Domain, Application, Infrastructure and Licensing, and copies the obfuscated DLLs back. Public names, properties,
anonymous types and EF migrations are kept, because EF Core and Razor need them; if you add code that finds a private
member by name with reflection, mark that member `[Obfuscation(Exclude = true)]`.
`build/publish.sh` does the same on Linux so an obfuscated build can be smoke-tested there.

Before compiling the installer, put the PostgreSQL 16 Windows installer in `installer/redist/` (see its README).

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
