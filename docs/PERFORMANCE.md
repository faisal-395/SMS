# Performance check (Phase 9)

**Target:** with 2,000 students and 24,000 vouchers, lists and reports load in under 2 seconds on a modest PC.

## Data set

Start the app in Development with the performance seed:

```bash
DevSeed__PerfStudents=2000 ConnectionStrings__Default="Host=localhost;Database=schoolms_perf;Username=postgres;Password=postgres" dotnet run --project src/SchoolMS.Web
```

`DevSeeder.SeedPerformanceDataAsync` adds students to the normal dev school until there are 2,000 active students, then:

- generates vouchers for all 12 months of the session through the real `VoucherService`;
- records monthly payments through the real `FeeCollectionService` (about one family in eight lets dues pile up);
- inserts a full session of daily attendance with bulk SQL.

| Table | Rows |
|---|---:|
| Students (active) | 2,000 |
| Fee vouchers | 24,000 |
| Payments | 15,732 |
| Student attendance | 446,369 |
| Audit log | 104,507 |

## Results

Machine: 4 vCPU (Xeon 2.1 GHz), 16 GB RAM, PostgreSQL 16 on the same machine, Debug build.
Each time runs from the moment of navigation until the data is on screen (headless Chromium, signed in as admin), and is the slowest of 3 runs after the first page load.

| Page / action | Time |
|---|---:|
| Dashboard (admin) | 0.6 s |
| All students (paged) | 0.3 s (first load 0.7 s) |
| Student search "Ali" | 0.3 s |
| Fee vouchers (paged) | 0.3 s (first load 0.6 s) |
| Defaulters | 0.7 s |
| Collection report | 0.4 s |
| Monthly summary | 0.2 s |
| Concessions | 0.3 s |
| Attendance % (whole school, month) | 0.4 s |
| Daily absentees | 0.5 s |
| Results | 0.3 s |
| Audit log (paged, 104k rows) | 0.3 s |
| Fee collection: search to suggestions | 0.9 s (includes typing debounce) |
| Fee collection: open account | 0.3 s |
| Student profile + Fees tab | 0.4 s |
| Global search | 0.8 s (includes typing debounce) |

**Every list and report is under 2 seconds.**

### Batch jobs and exports (not interactive lists; listed for reference)

| Job | Time |
|---|---:|
| Generate one month's vouchers for 2,000 students | 1–5 s |
| Students Excel export (2,000 rows) | 1.6 s |
| Collection Excel export for 9 months (15,700 payments) | 2.6 s |
| Vouchers PDF, one section (163 students) | 2.3 s |
| Vouchers PDF, whole school (2,000 students, 16 MB) | 15 s |

## Fixes made during the check

- **Attendance %** loaded every attendance row into memory (446k rows for a session). It now counts per student and status in SQL.
- **Attendance %, Defaulters, Collection report and Concessions** rendered every row at once (2,000 rows of progress bars took 1.4 to 1.9 s). They now page at 100 rows, with 50, 250 or 1,000 per page available. Totals and exports still cover every row.

## Notes for the pilot PC

- A "modest PC" for a school (4 GB RAM, dual core, SSD) should be within 2× of these numbers. Measure on the pilot PC and record the results in `FEEDBACK.md`.
- Print vouchers **class by class** rather than all 2,000 at once. Each class prints in a few seconds.
