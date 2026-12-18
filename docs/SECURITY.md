# Security pass (Phase 9)

What is enforced, and how each point is checked. Re-run the checks before every release.

## Pages and endpoints

| Rule | How it is enforced | Checked by |
|---|---|---|
| Every page needs a signed-in user | `Components/Pages/_Imports.razor` adds `[Authorize]` to every page; account pages are under `Components/Account` | `PageSecurityTests.Every_page_declares_authorization` |
| Only login, access-denied, setup, activation and error pages are anonymous | Explicit `[AllowAnonymous]` | `PageSecurityTests.Only_login_setup_and_error_pages_are_anonymous` |
| Each page names a permission policy | `@attribute [Authorize(Policy = Permissions.X.Y)]` | `PageSecurityTests.Every_policy_is_a_known_permission` |
| Teachers can't reach fee, payroll, staff, SMS, school setup or admin pages | Role → permission map in `RolePermissions` | `PageSecurityTests.Teachers_cannot_reach_…` |
| Accountants can't reach admin, exam or attendance pages; principals can't manage users or the licence | Same | `PageSecurityTests.Accountants_…`, `Principals_…` |
| File, PDF and Excel endpoints require a permission | `MapGroup(...).RequireAuthorization(policy)` in `Web/Infrastructure/*Endpoints.cs` | E2E crawl as a teacher (403/redirect) |
| Services check permissions again (defence in depth) | `user.Demand(Permissions…)` at the start of every write and report method | Service unit tests (`ForbiddenException`) |
| Teachers see only their sections, including lookups by id (student profile, photo, documents, results, marks, attendance) | `AccessScope.EnsureSectionAsync` / `EnsureStudentAsync` | `StudentTests.Teachers_only_see_students_in_their_sections`, `ExamTests.Teachers_…`, `AttendanceTests` |
| A refused or unknown id in a download returns 403/404, not 500 | `AppExceptionMiddleware` | Manual check |

## Accounts

- Passwords need at least 8 characters. After 5 failed sign-ins the account is locked for 5 minutes.
- Auth cookie: `SchoolMS.Auth`, HttpOnly, 10-hour sliding expiry. Data-protection keys are stored in `data/keys`.
- Disabled users are signed out at their next request (`RevalidatingAuthStateProvider`).
- Payments are append-only. A reversal needs a reason and the Admin or Principal role. Every change to students, fees, payments and marks is written to the audit log.

## Secrets

- The licence **private key** is never in the repo. `.gitignore` excludes `*.pem` except the public key, and `LicenseGen keygen` refuses to write inside a git repository.
  Check: `git log --all --name-only --format= | grep -iE '\.pem|\.lic|private'` shows only `src/SchoolMS.Licensing/Keys/public.pem`.
- The connection string with the generated database password is written by the installer to
  `C:\ProgramData\SchoolMS\config\appsettings.Local.json`, which only Administrators and SYSTEM can read.
  The `postgres/postgres` string in `appsettings.json` is the **development** default only.
- SMS gateway credentials are entered in SMS settings and stored in the database, not in files.

## Database not reachable from the LAN

- A fresh install sets `listen_addresses = 'localhost'`, and PostgreSQL's default `pg_hba.conf` accepts only local connections.
  The firewall rule the installer adds opens **only port 5080** (the web app) on private and domain networks.
- At every start, `SecurityCheck` reads `listen_addresses` and warns, in the log and on the admin dashboard, if:
  - PostgreSQL listens on the network,
  - the database is on another computer, or
  - the database login uses the development password.
- Manual check from another PC on the LAN: `Test-NetConnection <school-pc> -Port 5432` must fail, while `http://<school-pc>:5080` opens.

## Browser

- Response headers: `X-Content-Type-Options: nosniff`, `X-Frame-Options: SAMEORIGIN`, `Referrer-Policy: same-origin`, and a restrictive `Permissions-Policy`.
- Antiforgery tokens on forms. No CDN: all scripts, styles and fonts are served locally.

## Known limits (accepted for an on-premises LAN install)

- The app is served over plain HTTP on the school LAN. Use HTTPS (a certificate in Kestrel config) if the network is shared with untrusted devices.
- Obfuscation (Obfuscar) slows down reverse engineering but does not prevent it. The licence check relies on the ECDSA signature, not on hiding code.
