# Pilot feedback

Phase 9: run SchoolMS at one real school for at least one full fee cycle (generate vouchers, then collect and report),
and record what users say here. Add one entry per issue or request. Afterwards, sort the entries into **Must fix before
release**, **Next version** and **Won't do**.

## Pilot details

| | |
|---|---|
| School | _(name, city)_ |
| Students / staff | |
| Office PC | _(Windows version, RAM, disk)_ |
| Other devices | _(number of PCs, phones, tablets on the LAN)_ |
| Installed on | _(date, SchoolMS version)_ |
| Licence | _(edition, expiry)_ |
| Contact person | _(role only; keep personal details out of the repo)_ |

## Checklist for the pilot visit

- [ ] Installer runs on the school PC: PostgreSQL installed, service running, desktop shortcut works
- [ ] Another PC and a phone on the LAN can open SchoolMS; the database port (5432) is **not** reachable from them
- [ ] Activation with the school's licence file
- [ ] Setup wizard: profile, logo, session, classes
- [ ] Students imported from the school's existing Excel list
- [ ] Fee structure entered; one month of vouchers generated and printed (3 copies per page)
- [ ] One week of fee collection, with receipts printed on the school's printer
- [ ] Teachers mark attendance from their phones for one week
- [ ] One exam's marks entered; result cards printed
- [ ] Daily automatic backup seen in Administration → Backups; second copy to USB set up
- [ ] Restore tested on a copy (not the live PC)
- [ ] One month of salaries generated and slips printed
- [ ] Every user has a printed copy of the user guide for their role

## Feedback log

| # | Date | Role | Area | What happened / what they asked for | Severity | Decision |
|---|---|---|---|---|---|---|
| 1 | | | | | | |

**Severity:** Blocker (cannot work), Major (workaround exists), Minor (cosmetic or nice to have).

## Measurements to take on the school PC

| Check | Target | Result |
|---|---|---|
| Student list (all students) opens | < 2 s | |
| Fee collection search to account shown | < 2 s | |
| Defaulters report | < 2 s | |
| Voucher generation for one month | < 30 s | |
| Daily backup duration | | |
