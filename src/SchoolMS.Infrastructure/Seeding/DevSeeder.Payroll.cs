using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Attendance;
using SchoolMS.Application.Payroll;
using SchoolMS.Domain.Attendance;
using SchoolMS.Domain.Payroll;
using SchoolMS.Infrastructure.Persistence;

namespace SchoolMS.Infrastructure.Seeding;

public static partial class DevSeeder
{
    /// <summary>
    /// Salary components, the absence rule, ~6 weeks of staff attendance, October salaries paid and
    /// November salaries finalized (one with a bonus). December is left for the user to generate.
    /// </summary>
    private static async Task SeedPayrollAsync(IServiceProvider sp, CancellationToken ct)
    {
        var user = new SeedUser("accountant");
        var factory = ActivatorUtilities.CreateInstance<AppDbContextFactory>(sp, user);
        var clock = sp.GetRequiredService<IClock>();
        var today = clock.Today;

        await using (var db = factory.CreateDbContext())
        {
            db.PayrollSettings.Add(new PayrollSettings { DeductAbsences = true, FreeAbsencesPerMonth = 1, LatesPerAbsence = 3 });
            db.SalaryComponents.AddRange(
                new SalaryComponent { Name = "House rent", Kind = SalaryComponentKind.Allowance, CalcType = SalaryCalcType.PercentOfBasic, Amount = 30 },
                new SalaryComponent { Name = "Conveyance", Kind = SalaryComponentKind.Allowance, CalcType = SalaryCalcType.Fixed, Amount = 2500 },
                new SalaryComponent { Name = "Medical", Kind = SalaryComponentKind.Allowance, CalcType = SalaryCalcType.Fixed, Amount = 1500 },
                new SalaryComponent { Name = "EOBI", Kind = SalaryComponentKind.Deduction, CalcType = SalaryCalcType.Fixed, Amount = 370 });
            // The senior-most teacher gets a personal allowance.
            var senior = await db.Staff.Where(s => s.IsTeacher).OrderBy(s => s.JoinDate).FirstAsync(ct);
            db.SalaryComponents.Add(new SalaryComponent { Name = "Senior teacher allowance", Kind = SalaryComponentKind.Allowance, CalcType = SalaryCalcType.Fixed, Amount = 5000, StaffId = senior.Id });

            var staff = await db.Staff.AsNoTracking().Select(s => new { s.Id, s.JoinDate }).ToListAsync(ct);
            var settings = await db.AttendanceSettings.AsNoTracking().FirstAsync(ct);
            var from = new DateOnly(today.Year, today.Month, 1).AddMonths(-1);
            var holidayRows = await db.Holidays.AsNoTracking().Select(h => new { h.FromDate, h.ToDate, h.Title }).ToListAsync(ct);
            var holidays = AttendanceRules.ExpandHolidays(holidayRows.Select(h => (h.FromDate, h.ToDate, h.Title)), from, today);
            for (var d = from; d <= today; d = d.AddDays(1))
            {
                if (AttendanceRules.KindOf(d, settings.WeeklyOff, holidays) != DayKind.School) continue;
                foreach (var s in staff.Where(s => s.JoinDate <= d))
                {
                    var roll = Rng.Next(100);
                    var status = roll < 4 ? AttendanceStatus.Absent : roll < 10 ? AttendanceStatus.Late : roll < 12 ? AttendanceStatus.Leave : AttendanceStatus.Present;
                    db.StaffAttendance.Add(new StaffAttendance { StaffId = s.Id, Date = d, Status = status, Remarks = status == AttendanceStatus.Leave ? "Casual leave" : null });
                }
            }
            await db.SaveChangesAsync(ct);
        }

        var payroll = ActivatorUtilities.CreateInstance<PayrollService>(sp, (IAppDbContextFactory)factory, (ICurrentUser)user);
        var current = new DateOnly(today.Year, today.Month, 1);
        var twoBack = current.AddMonths(-2);
        var lastMonth = current.AddMonths(-1);

        await payroll.GenerateAsync(twoBack, null, ct);
        var older = await payroll.MonthAsync(twoBack, ct);
        await payroll.FinalizeAsync(older.Slips.Select(s => s.Id).ToList(), ct);
        await payroll.MarkPaidAsync(new MarkPaidRequest(older.Slips.Select(s => s.Id).ToList(), lastMonth.AddDays(2), "Bank transfer", null), ct);

        await payroll.GenerateAsync(lastMonth, null, ct);
        var recent = await payroll.MonthAsync(lastMonth, ct);
        var first = await payroll.GetSlipAsync(recent.Slips[0].Id, ct);
        first.Lines.Add(new SlipLineModel { Name = "Result bonus", Kind = SalaryComponentKind.Allowance, Amount = 3000, IsManual = true });
        first.Remarks = "Bonus for best section result";
        await payroll.SaveSlipAsync(first, ct);
        await payroll.FinalizeAsync(recent.Slips.Select(s => s.Id).ToList(), ct);
    }
}
