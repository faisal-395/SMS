---
title: SchoolMS User Guide
subtitle: For administrators, accountants and teachers
---

# SchoolMS User Guide

SchoolMS runs your school's admissions, fees, attendance, exams, staff and salaries on **one computer in the school office**.
Other computers, tablets and phones on the school network open it in a web browser. It works without the internet.

This guide has four parts:

1. **Getting started**: for everyone
2. **Administrator and principal**: setting up and running the school
3. **Accountant**: fees, receipts and salaries
4. **Teacher**: attendance, marks and results

---

## 1. Getting started

### Opening SchoolMS

- **On the office computer**, double-click the **SchoolMS** shortcut on the desktop.
- **On any other computer or phone** on the school Wi-Fi or network, open Chrome or Edge and type the address your administrator gives you, for example `http://192.168.1.10:5080`. Bookmark it.

![Login page](images/login.png)

Sign in with your **user name** and **password**. After **5 wrong passwords** the account is locked for 5 minutes.

To change your password, click your name in the top-right corner and choose **Change password**.

### Finding your way

![Dashboard](images/dashboard-admin.png)

- **Left menu:** shows only the pages you are allowed to use. Teachers do not see fees or administration.
- **Search box** at the top (press **/** to jump to it): type a student's name, admission number or father's name and press Enter to open the profile.
- **Dashboard:** shows today's numbers for your role. Click any card to open the full list.
- **Reports:** lists every report and export you are allowed to see, in one place.
- **Dark mode:** the moon button in the top bar.

Money is always shown in rupees, for example **Rs 12,500**. Dates are shown as **18 Dec 2026**.

### Printing

Vouchers, receipts, result cards, ID cards and certificates open as a **PDF** in a new tab. Press **Ctrl + P** to print.
Lists open in **Excel** from the green **Excel** button on each report.

### If something says "read-only"

A blue banner means SchoolMS is on its **free trial** and shows the last day. A red banner means the **licence or trial has ended**. You can still view, search, print and export everything, but you cannot save changes. Ask the administrator to renew the licence (see 2.9).

---

## 2. Administrator and principal

The **Admin** user can do everything. A **Principal** can do everything except manage users and the licence.

### 2.1 First-time setup

When SchoolMS is installed, a short wizard asks for the following. (SchoolMS starts with a **15-day free trial** unless your installer already contains your licence; see 2.9.)

1. School name, address, phone and logo. These are printed on every voucher and certificate.
2. The academic session, for example **2026-27, 1 Apr 2026 to 31 Mar 2027**.
3. Classes (Playgroup to Class 10 are suggested) and sections.
4. The administrator's user name and password. **Write the password down and keep it safe.**

### 2.2 School setup

| Menu | What to do there |
|---|---|
| School setup → **Profile** | School name, logo, address, phone, principal's name, admission number prefix. |
| School setup → **Sessions** | Add next year's session before promotion. Only one session is *active* at a time. |
| School setup → **Classes & sections** | Add classes in order, sections (A, B…), capacity and the **class teacher**. |
| School setup → **Subjects** | Subjects and which classes study them. |
| School setup → **Teacher assignments** | Which teacher teaches which subject in which section. Teachers only see these sections. |

### 2.3 Users and staff

- Staff & payroll → **Staff**: add every staff member with their salary details. For a teacher, click **Create login** on their row.
- Administration → **Users**: create, disable or reset the password of any login. Roles:
  - **Admin**: everything.
  - **Principal**: everything except users and licence.
  - **Accountant**: students, fees, SMS, staff and salaries.
  - **Teacher**: attendance, marks and results for their own sections only.

### 2.4 Students

- **New admission:** fill in the student, then the guardian. If a brother or sister is already in the school, search for the family so siblings are linked. The sibling discount depends on this.
- **All students:** filter by class, section or status; click a name for the profile with **Fees**, **Attendance** and **Results** tabs. From the profile you can print the admission form, change the section, upload documents and photos, or **withdraw** the student (this prints the School Leaving Certificate).
- **Import from Excel:** download the template, fill it in and upload it. Every row is checked first, and nothing is saved until all rows are correct.
- **ID cards:** on All students, choose a class and section, then click **ID cards**.

### 2.5 Promotion (end of the year)

1. Add next year's session in **Sessions** (do not make it active yet).
2. Make sure the **annual results** are complete (Exams → Results).
3. Open Students → **Promotion**, choose the class and section, the target session and the new section.
4. Students who **failed** are marked **Detain**, and students in the top class are marked **Graduate**. You can change any decision.
5. Click **Promote**. Running it again does not create duplicates.
6. Make the new session **active**. The first vouchers of the new session carry each student's unpaid dues forward.

### 2.6 Exams

| Menu | What to do there |
|---|---|
| Exams → **Exam terms** | Add terms, for example *Mid Term 40%* and *Final Term 60%*. Weights must add up to 100% for the annual result. |
| Exams → **Papers** | For each term and class, the subjects, total marks and pass marks. **Copy** saves time between classes. |
| Exams → **Grades & pass rules** | Grade scale (A+, A, B…), pass percentage, and whether failing one subject fails the whole result. |
| Exams → **Results** | Section results with positions; print **result cards**; export the **gazette** to Excel; **Publish** to lock the marks. |

### 2.7 Audit log

Administration → **Audit log** shows who changed what, and when, for students, fees, payments and marks. Payments are never deleted. A wrong payment is **reversed** with a reason, and the reversal is also recorded.

### 2.8 Backups (important)

SchoolMS backs up the database **every day by itself**. Administration → **Backups**:

- **Back up now** before any big change.
- **Second copy folder:** choose a USB drive or another disk so a copy survives if the computer fails. **Strongly recommended.**
- **Restore:** brings back the school as it was at that backup. A safety backup of the current data is taken first.

The dashboard shows a yellow warning if there has been no backup for 2 days.

### 2.9 Licence

Administration → **Licence** shows the licence status, the modules included, the number of students allowed and the expiry date.

- **Free trial:** without a licence, SchoolMS works fully for **15 days** from the day it was installed. A blue banner shows the last day. After that it becomes read-only until a licence is installed.
- To buy or renew, contact your SchoolMS supplier. They send a `.lic` file. Click **Choose licence file** (or paste its text) and click **Activate**. If your supplier gave you an installer made for your school, the licence is already inside it.
- You are warned 30 days before expiry. After expiry, SchoolMS becomes **read-only**, but no data is lost.

---

## 3. Accountant

### 3.1 Fee setup (once a year)

1. Fees → **Fee heads**: Tuition (monthly), Admission (one time), Annual charges, Exam fee (chosen months)…
2. Fees → **Fee structure**: the amount for each head and class in the session. Use **Copy from…** to copy last session's amounts, then adjust them.
3. Fees → **Fee settings**: due day (for example the 10th), late fine (fixed or per day, with a cap), sibling discount (for example 10% for the 2nd child and 20% for the 3rd), and the bank details printed on vouchers.
4. Fees → **Concessions**: per-student discounts (orphan, staff child, merit…) with a reason and an optional end date.

### 3.2 Monthly vouchers

![Vouchers](images/vouchers.png)

1. Fees → **Vouchers**, choose the month and click **Generate**. Each active student gets one voucher. Unpaid dues from earlier months appear on it as **arrears**.
   Generating again is safe: it only updates vouchers that have no payment yet.
2. Choose a class or section if you want, then click **Print** (all, class or section). Each A4 page has **three copies**: Bank, School and Student.
3. To add a one-off charge (a lost card, a trip), open the student's profile, go to the **Fees** tab and click **Add charge**.

### 3.3 Collecting fees

![Collect fee](images/collect.png)

1. Fees → **Collect fee**. Search by voucher number, admission number, name, family code or mobile number.
2. The right side shows every unpaid voucher, the late fine if the due date has passed, and the total payable.
3. Turn on **Pay for the whole family** to take one payment for all brothers and sisters.
4. Enter the **amount received**, the **method** (cash, bank, JazzCash, Easypaisa) and the reference number, then click the green **Receive Rs …** button.
5. The receipt appears. Print it on A4 or on an 80 mm **thermal** receipt printer.

Part payments are allowed and pay the **oldest month first**. Only the admin or principal can **waive the late fine** or **reverse** a payment.

### 3.4 Reports

| Report | Use it for |
|---|---|
| **Defaulters** | Students with unpaid dues and how many months overdue. Send a reminder SMS to all of them in one go. |
| **Collection report** | Money received between two dates, by method and by person. Match it with the cash in hand every evening. |
| **Monthly summary** | Billed, collected and outstanding for each class. |
| Student profile → **Fees** | The full ledger of one student: every voucher, payment and balance. |

All of them export to Excel.

### 3.5 SMS

SMS → **Send SMS** sends messages to a class, to defaulters, or to selected parents. Messages wait in the **Outbox** and are sent when the internet is available. **SMS settings** holds the SMS provider account.

### 3.6 Staff attendance and salaries

1. Staff & payroll → **Staff attendance**: mark staff present, absent or on leave each day.
2. **Allowances & rules**: allowances, deductions and the absence deduction rule.
3. **Monthly salaries**: choose the month, click **Generate**, check each slip (add a bonus or advance if needed), then **Finalize**. Print the slips and the salary sheet, or export it to Excel.

---

## 4. Teacher

You only see the **sections and subjects assigned to you**. If you see nothing, ask the principal to assign them in *Teacher assignments*.

### 4.1 Marking attendance

![Mark attendance](images/attendance.png)

1. Attendance → **Mark attendance** (or the **Mark attendance** button on your dashboard).
2. Choose your section. Today's date is filled in.
3. Everyone starts as **Present (P)**. Tap **A** (absent), **L** (late) or **Lv** (leave) for the students who are not present, or use **All present** / **All absent**. Late counts as present in attendance %.
4. Click **Save attendance**. Parents of absent students can get an SMS if the school has turned this on.

Attendance can be corrected for a few days. After that, only the administrator can change it. Holidays and weekly days off cannot be marked.

### 4.2 Entering marks

![Enter marks](images/marks.png)

1. Exams → **Enter marks**, then choose the exam and your section.
2. Click a subject you teach. Type the marks for each student and press **Tab** or **Enter** to go to the next one.
3. Tick **Absent** for a student who missed the paper. Leave a box blank if the paper is not marked yet.
4. Click **Save marks**. The **Entered** count (for example 13 / 13) shows how many students have marks, and the subject button turns green when all are done.

When the principal **publishes** the result, the marks are locked.

### 4.3 Results and remarks

- Exams → **Results**: your section's result, positions and grades. Print result cards from here.
- Exams → **Result remarks**: as class teacher, write a short remark for each student. It is printed on the result card.

---

## Help and support

- Keep the office computer **switched on during school hours**, because other computers connect to it.
- Do not uninstall PostgreSQL or delete the `C:\ProgramData\SchoolMS` folder. Your data and backups are there.
- For problems, note what you were doing and the time, then contact your SchoolMS supplier. They may ask for the log files in `C:\ProgramData\SchoolMS\logs`.
