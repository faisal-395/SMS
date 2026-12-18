using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Attendance;
using SchoolMS.Application.Common;
using SchoolMS.Application.Printing;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Payroll;

namespace SchoolMS.Application.Payroll;

/// <summary>
/// Monthly salary: generate draft slips, adjust them, finalize (read-only), then mark paid.
/// Regenerating refreshes draft slips only and keeps manual lines.
/// </summary>
public sealed class PayrollService(
    IAppDbContextFactory dbFactory, ICurrentUser user, IClock clock, ICurrentSchool school, StoragePaths paths, IPdfRenderer pdf, IExcelService excel)
{
    public static readonly string[] PaymentMethods = ["Cash", "Bank transfer", "Cheque"];

    public async Task<GenerateResult> GenerateAsync(DateOnly month, IReadOnlyList<Guid>? staffIds = null, CancellationToken ct = default)
    {
        user.Demand(Permissions.Payroll.Manage);
        month = PayrollCalculator.MonthStart(month);
        var end = month.AddMonths(1).AddDays(-1);
        if (month > PayrollCalculator.MonthStart(clock.Today).AddMonths(1))
            throw new BusinessRuleException("Salary can be generated up to next month only.");

        await using var db = dbFactory.Create();
        var rule = await PayrollSetupService.RuleAsync(db, ct);
        var staff = await db.Staff.AsNoTracking()
            .Where(s => StaffStatuses.OnRoll.Contains(s.Status) && s.JoinDate <= end && (staffIds == null || staffIds.Contains(s.Id)))
            .ToListAsync(ct);
        var components = await db.SalaryComponents.AsNoTracking().Where(c => c.IsActive).ToListAsync(ct);
        var holidays = await AttendanceQueries.HolidaysAsync(db, month, end, ct);
        var attendance = (await db.StaffAttendance.AsNoTracking().Where(a => a.Date >= month && a.Date <= end)
                .Select(a => new { a.StaffId, a.Date, a.Status }).ToListAsync(ct))
            .Where(a => !holidays.ContainsKey(a.Date))
            .GroupBy(a => a.StaffId).ToDictionary(g => g.Key, g => AttendanceCounts.From(g.Select(a => a.Status)));
        var ids = staff.Select(s => s.Id).ToList();
        var slips = await db.SalarySlips.Include(s => s.Lines).Where(s => s.Month == month && ids.Contains(s.StaffId)).ToDictionaryAsync(s => s.StaffId, ct);
        var seq = await NextSequenceAsync(db, month, ct);

        int created = 0, updated = 0, locked = 0, skipped = 0;
        foreach (var person in staff.OrderBy(s => s.EmployeeNo))
        {
            if (slips.TryGetValue(person.Id, out var slip) && slip.Status != SalarySlipStatus.Draft)
            {
                locked++;
                continue;
            }
            var mine = components.Where(c => c.StaffId == null || c.StaffId == person.Id).ToList();
            // A personal component replaces a school-wide one with the same name.
            var defs = mine.GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.OrderByDescending(c => c.StaffId != null).First())
                .Select(c => new ComponentDef(c.Name, c.Kind, c.CalcType, c.Amount)).ToList();
            var counts = attendance.GetValueOrDefault(person.Id) ?? AttendanceCounts.Zero;
            var manual = slip?.Lines.Where(l => l.IsManual).OrderBy(l => l.DisplayOrder)
                .Select(l => new PayLine(l.Name, l.Kind, l.Amount, true, l.IsAbsenceDeduction)).ToList() ?? [];
            var pay = PayrollCalculator.Calculate(person.BasicSalary, month, person.JoinDate, defs, counts, rule, manual);
            if (pay.PayableBasic <= 0 && pay.Allowances <= 0)
            {
                skipped++;
                continue;
            }
            if (slip is null)
            {
                slip = db.SalarySlips.Add(new SalarySlip { StaffId = person.Id, Month = month, SlipNo = $"SAL-{month:yyMM}-{seq++:000}", Status = SalarySlipStatus.Draft }).Entity;
                created++;
            }
            else
            {
                updated++;
            }
            slip.BasicSalary = person.BasicSalary;
            slip.DaysInMonth = PayrollCalculator.DaysIn(month);
            slip.DaysPresent = counts.Present;
            slip.DaysAbsent = counts.Absent;
            slip.DaysLate = counts.Late;
            slip.DaysLeave = counts.Leave;
            slip.PayableBasic = pay.PayableBasic;
            slip.UnpaidDays = pay.UnpaidDays;
            Apply(db, slip, pay.Lines);
        }
        await db.SaveChangesAsync(ct);
        return new GenerateResult(created, updated, locked, skipped);
    }

    /// <summary>
    /// Replaces a slip's lines and totals. Zero-amount manual lines are stored: they stop regeneration
    /// from bringing back an automatic line the user removed.
    /// </summary>
    private static void Apply(IAppDbContext db, SalarySlip slip, IReadOnlyList<PayLine> lines)
    {
        foreach (var old in slip.Lines) old.IsDeleted = true;
        var kept = lines.Where(l => l.Amount != 0 || l.IsManual).Select(l => l with { Name = l.Name.Trim(), Amount = Money.Round(l.Amount) }).ToList();
        var order = 0;
        foreach (var l in kept)
        {
            db.SalarySlipLines.Add(new SalarySlipLine
            {
                SlipId = slip.Id, Name = l.Name, Kind = l.Kind, Amount = l.Amount, IsManual = l.IsManual,
                IsAbsenceDeduction = l.IsAbsenceDeduction, DisplayOrder = order++,
            });
        }
        slip.Allowances = kept.Where(l => l.Kind == SalaryComponentKind.Allowance).Sum(l => l.Amount);
        slip.Deductions = kept.Where(l => l.Kind == SalaryComponentKind.Deduction).Sum(l => l.Amount);
        slip.NetSalary = slip.PayableBasic + slip.Allowances - slip.Deductions;
    }

    private static async Task<int> NextSequenceAsync(IAppDbContext db, DateOnly month, CancellationToken ct)
    {
        var prefix = $"SAL-{month:yyMM}-";
        var last = await db.SalarySlips.IgnoreQueryFilters([QueryFilters.SoftDelete]).Where(s => s.SlipNo.StartsWith(prefix))
            .Select(s => s.SlipNo).ToListAsync(ct);
        return last.Select(n => int.TryParse(n[prefix.Length..], out var x) ? x : 0).DefaultIfEmpty(0).Max() + 1;
    }

    public async Task<MonthPayroll> MonthAsync(DateOnly month, CancellationToken ct = default)
    {
        user.Demand(Permissions.Payroll.Manage);
        month = PayrollCalculator.MonthStart(month);
        var end = month.AddMonths(1).AddDays(-1);
        await using var db = dbFactory.Create();
        var rows = await Rows(db, month).ToListAsync(ct);
        var have = rows.Select(r => r.StaffId).ToList();
        var missing = await db.Staff.CountAsync(s => StaffStatuses.OnRoll.Contains(s.Status) && s.JoinDate <= end && !have.Contains(s.Id), ct);
        return new MonthPayroll(month, rows, missing);
    }

    private static IQueryable<SlipRow> Rows(IAppDbContext db, DateOnly month) =>
        db.SalarySlips.AsNoTracking().Where(s => s.Month == month).OrderBy(s => s.Staff!.EmployeeNo)
            .Select(s => new SlipRow(s.Id, s.SlipNo, s.StaffId, s.Staff!.EmployeeNo, s.Staff.FullName, s.Staff.Designation, s.BasicSalary, s.PayableBasic,
                s.Allowances, s.Deductions, s.NetSalary, s.DaysAbsent, s.DaysLate, s.UnpaidDays, s.Status, s.PaidOn, s.PaymentMethod, s.Month));

    public async Task<SlipEditModel> GetSlipAsync(Guid id, CancellationToken ct = default)
    {
        user.Demand(Permissions.Payroll.Manage);
        await using var db = dbFactory.Create();
        var s = await db.SalarySlips.AsNoTracking().Include(x => x.Staff).Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new NotFoundException("Salary slip");
        return new SlipEditModel
        {
            Id = s.Id, SlipNo = s.SlipNo, StaffName = s.Staff!.FullName, Designation = s.Staff.Designation, Month = s.Month,
            BasicSalary = s.BasicSalary, PayableBasic = s.PayableBasic, DaysInMonth = s.DaysInMonth, DaysAbsent = s.DaysAbsent, DaysLate = s.DaysLate,
            DaysLeave = s.DaysLeave, UnpaidDays = s.UnpaidDays, Status = s.Status, Remarks = s.Remarks,
            Lines = s.Lines.OrderBy(l => l.DisplayOrder).Select(l => new SlipLineModel
                { Name = l.Name, Kind = l.Kind, Amount = l.Amount, IsManual = l.IsManual, IsAbsenceDeduction = l.IsAbsenceDeduction }).ToList(),
        };
    }

    /// <summary>
    /// Saves edited lines of a draft slip. Every line the user keeps becomes manual, so regeneration keeps it;
    /// lines the user removes are dropped until the next regeneration re-adds automatic ones.
    /// </summary>
    public async Task SaveSlipAsync(SlipEditModel m, CancellationToken ct = default)
    {
        user.Demand(Permissions.Payroll.Manage);
        foreach (var l in m.Lines)
        {
            if (string.IsNullOrWhiteSpace(l.Name)) throw new BusinessRuleException("Every line needs a name.");
            if (l.Name.Trim().Length > 60) throw new BusinessRuleException("Line names can be at most 60 characters.");
            if (l.Amount < 0) throw new BusinessRuleException($"{l.Name}: the amount cannot be negative.");
        }
        if (m.Lines.GroupBy(l => l.Name.Trim(), StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
            throw new BusinessRuleException("Two lines have the same name.");
        if (m.Remarks?.Length > 300) throw new BusinessRuleException("Remarks can be at most 300 characters.");

        await using var db = dbFactory.Create();
        var slip = await db.SalarySlips.Include(s => s.Lines).FirstOrDefaultAsync(s => s.Id == m.Id, ct) ?? throw new NotFoundException("Salary slip");
        if (slip.Status != SalarySlipStatus.Draft) throw new BusinessRuleException("Only draft slips can be changed.");
        var original = slip.Lines.ToDictionary(l => l.Name, StringComparer.OrdinalIgnoreCase);
        var lines = m.Lines.Select(l =>
        {
            // Unchanged automatic lines stay automatic; anything edited or added becomes manual.
            var same = original.TryGetValue(l.Name.Trim(), out var o) && !o.IsManual && o.Amount == Money.Round(l.Amount) && o.Kind == l.Kind;
            return new PayLine(l.Name.Trim(), l.Kind, l.Amount, IsManual: !same, IsAbsenceDeduction: l.Name.Trim().Equals(PayrollCalculator.AbsenceLineName, StringComparison.OrdinalIgnoreCase));
        }).ToList();
        // A removed automatic line is kept as a manual zero so regeneration does not bring it back.
        foreach (var removed in original.Values.Where(o => !o.IsManual && lines.All(l => !l.Name.Equals(o.Name, StringComparison.OrdinalIgnoreCase))))
            lines.Add(new PayLine(removed.Name, removed.Kind, 0, true, removed.IsAbsenceDeduction));
        if (slip.PayableBasic + lines.Where(l => l.Kind == SalaryComponentKind.Allowance).Sum(l => l.Amount) - lines.Where(l => l.Kind == SalaryComponentKind.Deduction).Sum(l => l.Amount) < 0)
            throw new BusinessRuleException("Deductions are more than the salary.");
        Apply(db, slip, lines);
        slip.Remarks = m.Remarks.Clean();
        await db.SaveChangesAsync(ct);
    }

    public async Task<int> FinalizeAsync(IReadOnlyList<Guid> slipIds, CancellationToken ct = default)
    {
        user.Demand(Permissions.Payroll.Manage);
        await using var db = dbFactory.Create();
        var slips = await db.SalarySlips.Include(s => s.Staff).Where(s => slipIds.Contains(s.Id) && s.Status == SalarySlipStatus.Draft).ToListAsync(ct);
        if (slips.FirstOrDefault(s => s.NetSalary < 0) is { } bad)
            throw new BusinessRuleException($"{bad.Staff!.FullName}: deductions are more than the salary.");
        foreach (var s in slips)
        {
            s.Status = SalarySlipStatus.Finalized;
            s.FinalizedAt = clock.UtcNow;
            s.FinalizedBy = user.UserName;
        }
        await db.SaveChangesAsync(ct);
        return slips.Count;
    }

    /// <summary>Returns finalized (unpaid) slips to draft so they can be corrected.</summary>
    public async Task<int> ReopenAsync(IReadOnlyList<Guid> slipIds, CancellationToken ct = default)
    {
        user.Demand(Permissions.Payroll.Manage);
        if (!user.IsInRole(Roles.Admin) && !user.IsInRole(Roles.Principal) && !user.IsInRole(Roles.Vendor))
            throw new ForbiddenException();
        await using var db = dbFactory.Create();
        var slips = await db.SalarySlips.Where(s => slipIds.Contains(s.Id) && s.Status == SalarySlipStatus.Finalized).ToListAsync(ct);
        foreach (var s in slips)
        {
            s.Status = SalarySlipStatus.Draft;
            s.FinalizedAt = null;
            s.FinalizedBy = null;
        }
        await db.SaveChangesAsync(ct);
        return slips.Count;
    }

    public async Task<int> MarkPaidAsync(MarkPaidRequest r, CancellationToken ct = default)
    {
        user.Demand(Permissions.Payroll.Manage);
        if (!PaymentMethods.Contains(r.Method)) throw new BusinessRuleException("Choose a payment method.");
        if (r.PaidOn > clock.Today) throw new BusinessRuleException("The payment date cannot be in the future.");
        await using var db = dbFactory.Create();
        var slips = await db.SalarySlips.Where(s => r.SlipIds.Contains(s.Id)).ToListAsync(ct);
        if (slips.Any(s => s.Status == SalarySlipStatus.Draft)) throw new BusinessRuleException("Finalize the slips before marking them paid.");
        var toPay = slips.Where(s => s.Status == SalarySlipStatus.Finalized).ToList();
        if (toPay.Any(s => r.PaidOn < s.Month)) throw new BusinessRuleException("The payment date is before the salary month.");
        foreach (var s in toPay)
        {
            s.Status = SalarySlipStatus.Paid;
            s.PaidOn = r.PaidOn;
            s.PaymentMethod = r.Method;
            s.PaymentReference = r.Reference.Clean();
        }
        await db.SaveChangesAsync(ct);
        return toPay.Count;
    }

    /// <summary>Deletes draft slips (e.g. generated by mistake). Finalized and paid slips cannot be deleted.</summary>
    public async Task<int> DeleteDraftsAsync(IReadOnlyList<Guid> slipIds, CancellationToken ct = default)
    {
        user.Demand(Permissions.Payroll.Manage);
        await using var db = dbFactory.Create();
        var slips = await db.SalarySlips.Include(s => s.Lines).Where(s => slipIds.Contains(s.Id) && s.Status == SalarySlipStatus.Draft).ToListAsync(ct);
        foreach (var s in slips)
        {
            s.IsDeleted = true;
            foreach (var l in s.Lines) l.IsDeleted = true;
        }
        await db.SaveChangesAsync(ct);
        return slips.Count;
    }

    public async Task<IReadOnlyList<SlipRow>> StaffSlipsAsync(Guid staffId, CancellationToken ct = default)
    {
        user.Demand(Permissions.Payroll.Manage);
        await using var db = dbFactory.Create();
        return await db.SalarySlips.AsNoTracking().Where(s => s.StaffId == staffId).OrderByDescending(s => s.Month)
            .Select(s => new SlipRow(s.Id, s.SlipNo, s.StaffId, s.Staff!.EmployeeNo, s.Staff.FullName, s.Staff.Designation, s.BasicSalary, s.PayableBasic,
                s.Allowances, s.Deductions, s.NetSalary, s.DaysAbsent, s.DaysLate, s.UnpaidDays, s.Status, s.PaidOn, s.PaymentMethod, s.Month))
            .Take(24).ToListAsync(ct);
    }

    // ---- Printing ----

    public async Task<byte[]> SlipsPdfAsync(IReadOnlyList<Guid>? slipIds, DateOnly? month, CancellationToken ct = default)
    {
        user.Demand(Permissions.Payroll.Manage);
        await using var db = dbFactory.Create();
        var q = db.SalarySlips.AsNoTracking().Include(s => s.Staff).Include(s => s.Lines).AsQueryable();
        if (slipIds is { Count: > 0 }) q = q.Where(s => slipIds.Contains(s.Id));
        else if (month is { } m) { var start = PayrollCalculator.MonthStart(m); q = q.Where(s => s.Month == start); }
        else throw new BusinessRuleException("Choose slips or a month to print.");
        var slips = await q.OrderBy(s => s.Staff!.EmployeeNo).ToListAsync(ct);
        if (slips.Count == 0) throw new BusinessRuleException("There are no salary slips to print.");
        var data = slips.Select(s => new SalarySlipPrint(
            s.SlipNo, s.Month, s.Staff!.EmployeeNo, s.Staff.FullName, s.Staff.FatherName, s.Staff.Designation, s.Staff.Cnic, s.Staff.JoinDate,
            s.BasicSalary, s.PayableBasic, s.DaysInMonth, s.DaysAbsent, s.DaysLate, s.DaysLeave, s.UnpaidDays,
            s.Lines.Where(l => l.Amount != 0).OrderBy(l => l.DisplayOrder).Select(l => new PayLine(l.Name, l.Kind, l.Amount, l.IsManual, l.IsAbsenceDeduction)).ToList(),
            s.Allowances, s.Deductions, s.NetSalary, Money.InWords(s.NetSalary),
            s.Status.ToString(), s.PaidOn, s.PaymentMethod, s.Remarks)).ToList();
        return pdf.SalarySlips(new SalarySlipsData(PrintHelpers.Header(school, paths), school.School?.PrincipalName, data));
    }

    public async Task<byte[]> SheetPdfAsync(DateOnly month, CancellationToken ct = default)
    {
        var m = await MonthAsync(month, ct);
        if (m.Slips.Count == 0) throw new BusinessRuleException("No salary has been generated for this month.");
        return pdf.SalarySheet(new SalarySheetData(PrintHelpers.Header(school, paths), m.Month, m.Slips));
    }

    public async Task<byte[]> SheetExcelAsync(DateOnly month, CancellationToken ct = default)
    {
        var m = await MonthAsync(month, ct);
        string[] headers = ["Slip no", "Emp. no", "Name", "Designation", "Basic", "Payable basic", "Allowances", "Deductions", "Absent", "Late", "Unpaid days", "Net salary", "Status", "Paid on", "Method"];
        var rows = m.Slips.Select(s => (IReadOnlyList<object?>)
        [
            s.SlipNo, s.EmployeeNo, s.Name, s.Designation, s.BasicSalary, s.PayableBasic, s.Allowances, s.Deductions, s.DaysAbsent, s.DaysLate,
            s.UnpaidDays, s.NetSalary, s.Status.ToString(), s.PaidOn, s.PaymentMethod,
        ]);
        return excel.Write(new ExcelSheet("Salary sheet", headers, rows, Title: $"{school.School?.Name} — Salary sheet {m.Month:MMMM yyyy}"));
    }
}
