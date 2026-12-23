# PLAN.md — SchoolMS build plan

Build in order. Each phase ends with **Done when** checks. Don't start the next phase until they pass.
Read `CLAUDE.md` first for stack and conventions.

---

## Phase 0 — Scaffold & foundation

- [x] Create the solution and projects from the CLAUDE.md layout (`Domain`, `Application`, `Infrastructure`, `Licensing`, `Web`, `tools/LicenseGen`, `tests/Tests`) with correct project references.
- [x] Web: Blazor Web App, Interactive Server render mode, MudBlazor installed, main layout with a side nav menu (grouped by module), top bar showing school name, logged-in user and the license banner area.
- [x] Infrastructure: `AppDbContext` with snake_case naming, `BaseEntity`, global query filters for `SchoolId` and `IsDeleted`, an audit interceptor stub, and `IDbContextFactory` registration.
- [x] `ICurrentSchool` service (on-prem: reads the single School row and caches it).
- [x] ASP.NET Core Identity with Guid keys, roles from CLAUDE.md, a permission-policy system (`Permissions` static class + policy provider), and login/logout pages styled with MudBlazor.
- [x] Serilog to `logs/schoolms-.log` (daily rolling, keep 30 days).
- [x] Windows Service support: `UseWindowsService()`, and Kestrel listening on a configurable port (default `http://0.0.0.0:5080`) for LAN access.
- [x] First-run setup wizard: when no School exists, ask for the school profile and create the Admin user.
- [x] `DevSeeder` (Development only).
- [x] A basic xUnit project that builds and runs.

**Done when:** the app runs, the first-run wizard creates a school and admin, login works, a second PC on the LAN can open the app in a browser, and `dotnet test` passes.

---

## Phase 1 — School setup

Entities: `School`, `AcademicSession`, `Class`, `Section`, `Subject`, `ClassSubject`, `TeacherAssignment`.

- [x] **School profile:** name, logo upload (stored on disk under `data/uploads`), address, phone, email, principal name, registration no.
- [x] **Academic sessions:** name (e.g. "2026-27"), start and end dates, `IsActive`. Exactly one session can be active.
- [x] **Classes:** name (Playgroup, Nursery, Prep, 1–10, or custom), `DisplayOrder` (used for promotion order).
- [x] **Sections:** per class (A, B, …), capacity, class teacher (Staff, linked in Phase 6; nullable for now).
- [x] **Subjects:** name, code. Map subjects to classes.
- [x] **Teacher assignments:** teacher ↔ section ↔ subject, per session.
- [x] CRUD pages for all of the above, with validation.

**Done when:** an admin can fully configure a school from scratch through the UI.

---

## Phase 2 — Students & admissions

Entities: `Student`, `Guardian`, `Family`, `Enrollment`, `StudentDocument`, `Withdrawal`.

- [x] **Student:** admission no (auto, configurable prefix), admission date, full name, father name, gender, DOB, B-Form no, religion (optional), photo, address, previous school, blood group (optional), status (Active / Withdrawn / Graduated).
- [x] **Guardian:** name, relation, CNIC, mobile (used for SMS), WhatsApp no, occupation, address.
- [x] **Family:** siblings grouped under one family (same guardian). Used for sibling discounts and family vouchers.
- [x] **Enrollment:** student + session + section + roll no. A student has one enrollment per session.
- [x] **Admission form** page (student + guardian in one flow; link to an existing family by guardian CNIC or mobile).
- [x] **Student list:** server-side paging; filter by class, section, status; search by name, admission no or guardian mobile.
- [x] **Student profile page** with tabs: Info, Fees (Phase 3), Attendance (Phase 4), Results (Phase 5), Documents.
- [x] **Excel import** of existing students (template download → upload → validation preview → import). This is critical for onboarding schools that already have data.
- [x] **Promotion wizard:** pick a source session/class/section and a target session/class/section, list students with pass/fail (from results once Phase 5 exists; manual for now), and bulk promote. Detained students stay in the same class.
- [x] **Withdrawal:** date, reason, dues check (warn if fees are pending once Phase 3 exists), and a **School Leaving Certificate PDF**.
- [x] Printable admission form and student ID card PDFs.
- [x] Enforce the license `MaxStudents` limit on new admissions (stub until Phase 8).

**Done when:** students can be admitted, imported, searched, promoted and withdrawn, and the SLC prints correctly.

---

## Phase 3 — Fees (most important module)

Entities: `FeeHead`, `FeeStructure`, `Concession`, `FeeVoucher`, `FeeVoucherLine`, `Payment`, `FeeSettings`.

### Setup
- [x] **Fee heads:** Tuition, Admission, Annual, Exam, Transport, Lab, Computer, etc. Frequency: Monthly / One-time / Annual / Custom months.
- [x] **Fee structure:** amount per head per class per session.
- [x] **Concessions per student:** per head, percentage or fixed, with a reason (Sibling, Staff child, Orphan, Merit, Custom) and optional expiry.
- [x] **Sibling rule (configurable):** e.g. 2nd child 10% off tuition, 3rd+ 20%. Applied automatically by family.
- [x] **Fee settings:** voucher due day, late fine (fixed amount or per-day, with a cap), bank name, account title, account no shown on the voucher, voucher footer note.

### Vouchers
- [x] **Bulk generate** vouchers for a month: select session and month, all or selected classes. Each voucher contains:
  - lines for each applicable head (after concessions)
  - **arrears** (unpaid balance from earlier vouchers)
  - **late fine** (calculated at payment time if paid after the due date)
- [x] Generation is **idempotent**: one voucher per student per month. Regenerating updates unpaid vouchers and never touches paid ones.
- [x] Voucher number format: `{YYMM}-{sequence}`, unique per school.
- [x] **Family voucher option:** one combined voucher for all siblings (configurable per school).
- [x] Manual one-off charges added to a student (fine, lost book, trip fee).
- [x] **Voucher PDF:** A4, 3 copies (Bank / School / Student), school logo, student, class, month, lines, arrears, total, due date, amount after due date. Bulk print by class.

### Collection
- [x] **Collect fee** screen: search by voucher no, admission no or name; show outstanding amount; record a payment (cash / bank / JazzCash / Easypaisa / other, with a reference no). Partial payments are allowed.
- [x] Payment allocation: oldest dues first (arrears → current lines).
- [x] **Receipt PDF** (A4 half page; optionally an 80 mm thermal receipt).
- [x] **Payment reversal** (Admin/Principal only, reason required, audited). No edits or deletes.

### Reports
- [x] Daily collection report (by date range, by user, by payment method).
- [x] **Defaulters list** (by class, by months overdue, with guardian mobile) plus an export to Excel.
- [x] Student fee ledger (all vouchers and payments, running balance).
- [x] Monthly summary: billed vs collected vs outstanding, by class.

### Tests (required)
- [x] Concession math, sibling rule, arrears carry-forward, late fine with cap, partial payment allocation, idempotent regeneration, payment reversal restoring the balance.

**Done when:** an accountant can generate a month's vouchers for the whole school, print them, collect full and partial payments, and get correct defaulter and collection reports. All fee tests pass.

---

## Phase 4 — Attendance & SMS

Entities: `StudentAttendance`, `SmsTemplate`, `SmsOutbox`.

- [x] **Daily attendance grid:** a teacher picks a section and date; everyone defaults to Present; tap to mark Absent / Late / Leave; save. One record per student per date. Teachers only see their own sections.
- [x] Edits allowed for N days back (configurable); after that, Admin only.
- [x] Holiday calendar (school holidays are excluded from attendance %).
- [x] Reports: monthly attendance register per section (printable), student attendance %, daily absentee list.
- [x] **SMS:** `ISmsGateway` interface with implementations:
  - `NullSmsGateway` (default; logs only)
  - `HttpSmsGateway` (configurable URL template for a Pakistani SMS API provider)
  - A GSM modem/AT-command gateway can be added later.
- [x] SMS templates with placeholders (`{StudentName}`, `{Class}`, `{Date}`, `{Amount}`, `{DueDate}`).
- [x] **Outbox pattern:** messages go into `SmsOutbox`, and a background service sends them with retries when online. A UI shows pending, sent and failed messages.
- [x] Triggers: absent alert (after attendance is saved), fee reminder (bulk, from the defaulters list), custom bulk message to a class or the whole school.

**Done when:** attendance can be marked and reported, and SMS messages queue offline and send when a gateway is configured.

---

## Phase 5 — Exams & results

Entities: `ExamTerm`, `ExamPaper`, `Mark`, `GradeScale`.

- [x] **Exam terms:** e.g. First Term, Mid Term, Final, per session, with a weightage for the annual result (configurable).
- [x] **Exam papers:** term + class + subject, total marks, passing marks, date.
- [x] **Marks entry grid:** a teacher picks a term, section and subject and enters obtained marks, or ticks Absent. Validates obtained ≤ total. Teachers only see their own subjects. Locking: once the Admin publishes results, marks become read-only.
- [x] **Grade scale** (configurable): e.g. A+ ≥ 90, A ≥ 80, B ≥ 70, C ≥ 60, D ≥ 50, F < 50, with remarks.
- [x] **Result calculation:** totals, percentage, grade, pass/fail (fail if any subject is below passing marks; configurable), and **class/section position** (ties share a position).
- [x] **Result card PDF** (per student; bulk print per section), with school logo, subjects, marks, grade, position, attendance %, teacher remarks and signature lines.
- [x] Section result sheet / gazette (printable, plus an Excel export).
- [x] Feed pass/fail into the Phase 2 promotion wizard.

### Tests (required)
- [x] Grade boundaries, percentage rounding, absent handling, pass/fail rule, position ties, weighted annual result.

**Done when:** marks entry through result-card printing works for a full section, and promotion uses the results.

---

## Phase 6 — Staff & payroll

Entities: `Staff`, `StaffAttendance`, `SalaryComponent`, `SalarySlip`.

- [x] **Staff:** name, father name, CNIC, mobile, address, designation, qualification, join date, basic salary, status, and an optional linked login user (for teachers).
- [x] Link Staff → Section class teacher and → TeacherAssignment (from Phase 1).
- [x] Staff attendance (daily grid, same pattern as students).
- [x] Salary components: allowances and deductions (fixed or %); absence deduction rule (configurable).
- [x] **Monthly salary generation:** slips for all staff, editable before finalizing; then finalize and mark paid.
- [x] Salary slip PDF plus a monthly salary sheet report.

**Done when:** monthly salaries can be generated, adjusted, finalized and printed.

---

## Phase 7 — Dashboard & reports

- [x] **Dashboard** (role-based):
  - Admin/Principal: total students (by class), today's attendance %, this month's fee billed / collected / outstanding, a recent admissions and withdrawals count, defaulter count.
  - Accountant: today's collection, month collection, top defaulters.
  - Teacher: their sections, today's attendance status, pending marks entry.
- [x] Reports hub page listing every report, with filters and PDF/Excel export.
- [x] Global search (student by name or admission no; voucher by number).

**Done when:** each role lands on a useful dashboard and every report exports correctly.

---

## Phase 8 — Licensing, backup, protection, installer

### Licensing (`SchoolMS.Licensing` + `tools/SchoolMS.LicenseGen`)
- [x] **Machine ID:** SHA-256 of motherboard serial + system disk serial + machine GUID (WMI / registry), formatted as a short readable code shown on an "Activation" page.
- [x] **License file:** JSON `{ schoolName, machineId, edition, maxStudents, issuedAt, expiresAt, features[] }` + an **ECDSA P-256 signature** (`System.Security.Cryptography.ECDsa`). The public key is embedded in the app; the private key lives only with the LicenseGen tool.
- [x] Activation page: show the machine ID, upload or paste the license, verify, and store it in `data/license.lic`.
- [x] Status checks at startup and daily: Valid / ExpiringSoon (≤ 30 days → banner) / Expired / Invalid (→ read-only mode, from CLAUDE.md).
- [x] Detect clock tampering: store the last-seen date in the DB; if the system date goes backwards significantly, treat the license as Invalid.
- [x] LicenseGen console app: `licensegen --school "ABC School" --machine XXXX --expires 2027-12-31 --max-students 800 --key path/to/private.pem`.
- [x] LicenseGen desktop app (`tools/SchoolMS.LicenseGen.Desktop`, WPF, added on request, same design as the POS License Manager): packages and module tick boxes, issue / renew / check licences, register of schools, automatic DPAPI-protected signing key with backup/import; its own offline installer (`installer/licensegen.iss`, `build/build-installers.ps1`).
- [x] Licence modules (added on request): `attendance`, `exams`, `sms`, `payroll` in the licence's `features`; packages Basic / Standard / Pro. Unlicensed modules lose their permissions (menu, pages, services); without a genuine licence all stay visible read-only.
- [x] Licences without a computer ID, 15-day free trial from the first start (all modules, then read-only), and a Build installer tab in the generator: trial installer or one school's installer with its licence inside (added on request).

### Backup & restore
- [x] Background service: daily `pg_dump` (custom format) to `backups/`, keeping the last 30, plus an optional second path (USB / D drive).
- [x] Backup now / restore from file pages (Admin only, with a confirm step; restore makes a safety backup first).
- [x] Dashboard warning if the last successful backup is more than 2 days old.

### Code protection
- [x] Release publish profile: `dotnet publish -c Release -r win-x64 --self-contained`, then run Obfuscar on Domain, Application, Infrastructure and Licensing (exclude EF entity/DTO names that break reflection; test the obfuscated build).
- [x] Strip PDBs from release output.

### Installer (`installer/setup.iss`, Inno Setup)
- [x] Installs the app to `C:\Program Files\SchoolMS`, data to `C:\ProgramData\SchoolMS` (uploads, backups, logs, license).
- [x] Installs PostgreSQL silently (or detects an existing one), sets a random strong password, keeps `listen_addresses = 'localhost'`, and writes the connection string.
- [x] Runs migrations, registers and starts the Windows Service, adds a Windows Firewall rule for the app port, and creates a desktop shortcut that opens `http://localhost:5080`.
- [x] Upgrade path: installing over an existing install backs up the DB, replaces the binaries, runs migrations and restarts the service.
- [x] Uninstaller keeps the data folder unless the user explicitly chooses to remove it.

> Status: built and tested on Linux (licensing, activation, read-only, backups/restore, obfuscated build, win-x64 publish). The Inno Setup installer has **not yet been run on a real Windows PC**: do that before the pilot (see docs/RELEASE.md).

**Done when:** a clean Windows PC goes from installer → activation → working app reachable from other LAN PCs; backups run; an expired license switches the app to read-only.

---

## Phase 9 — Hardening & pilot

- [x] Test the full flows end to end with seeded data for a full year (sessions, promotions, 12 months of fees). _(`tests/.../Flows/FullYearFlowTests.cs`)_
- [x] Performance check: 2,000 students, 24,000 vouchers. Lists and reports should load in under 2 seconds on a modest PC. _(see `docs/PERFORMANCE.md`; re-measure on the pilot PC)_
- [x] Security pass: every page has a policy, teachers can't reach fee or admin pages, there are no secrets in the repo, and the DB isn't reachable from the LAN. _(see `docs/SECURITY.md`)_
- [x] User guide (Markdown → PDF) for Admin, Accountant and Teacher. _(`docs/user-guide/`, rebuilt with `build/guide`)_
- [ ] Pilot with one real school and collect feedback in `FEEDBACK.md`. _(template and visit checklist ready; needs a real school)_

---

## Later (not in MVP — do NOT build unless asked)

- Parent portal / mobile app (via an API + cloud sync)
- Cloud multi-school hosting (SaaS)
- Online fee payment (JazzCash / Easypaisa / 1Link)
- Timetable, homework diary, notices
- Transport routes, library, expense tracking, inventory
- Multiple campuses per school
- Urdu UI
