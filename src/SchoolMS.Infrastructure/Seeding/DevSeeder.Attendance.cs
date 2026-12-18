using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Attendance;
using SchoolMS.Application.Messaging;
using SchoolMS.Domain.Attendance;
using SchoolMS.Domain.Messaging;
using SchoolMS.Domain.Students;
using SchoolMS.Infrastructure.Persistence;

namespace SchoolMS.Infrastructure.Seeding;

public static partial class DevSeeder
{
    /// <summary>Holidays for the session, ~6 weeks of attendance, SMS templates and a few queued alerts.</summary>
    private static async Task SeedAttendanceAsync(IServiceProvider sp, SeedContext ctx, CancellationToken ct)
    {
        var factory = ActivatorUtilities.CreateInstance<AppDbContextFactory>(sp, new SeedUser("teacher"));
        var clock = sp.GetRequiredService<IClock>();
        var today = clock.Today;
        await using var db = factory.CreateDbContext();

        (string Title, DateOnly From, DateOnly To)[] holidays =
        [
            ("Labour Day", new(2026, 5, 1), new(2026, 5, 1)),
            ("Eid ul Adha", new(2026, 5, 26), new(2026, 5, 29)),
            ("Summer vacation", new(2026, 6, 1), new(2026, 7, 31)),
            ("Independence Day", new(2026, 8, 14), new(2026, 8, 14)),
            ("Eid Milad un Nabi", new(2026, 8, 26), new(2026, 8, 26)),
            ("Iqbal Day", new(2026, 11, 9), new(2026, 11, 9)),
            ("Quaid-e-Azam Day", new(2026, 12, 25), new(2026, 12, 25)),
            ("Winter vacation", new(2026, 12, 26), new(2026, 12, 31)),
            ("Kashmir Day", new(2027, 2, 5), new(2027, 2, 5)),
            ("Pakistan Day", new(2027, 3, 23), new(2027, 3, 23)),
        ];
        foreach (var h in holidays) db.Holidays.Add(new Holiday { Title = h.Title, FromDate = h.From, ToDate = h.To });
        db.AttendanceSettings.Add(new AttendanceSettings { EditDaysBack = 3, WeeklyOffDays = "0", AbsentSms = true });
        foreach (var t in SmsQueue.DefaultTemplates) db.SmsTemplates.Add(new SmsTemplate { Name = t.Name, Purpose = t.Purpose, Body = t.Body });
        db.SmsSettings.Add(new SmsSettings { Provider = SmsProvider.None, SenderId = "ALNOOR" });
        await db.SaveChangesAsync(ct);

        var students = await db.Enrollments.AsNoTracking()
            .Where(e => e.SessionId == ctx.ActiveSessionId && e.Student!.Status == StudentStatus.Active)
            .Select(e => new { e.StudentId, e.SectionId, e.Student!.AdmissionDate, e.Student.FullName, e.Student.FatherName, e.Student.AdmissionNo,
                e.Student.Guardian!.Mobile, Label = e.Section!.Class!.Name + " - " + e.Section.Name })
            .ToListAsync(ct);
        var holidayMap = AttendanceRules.ExpandHolidays(holidays.Select(h => (h.From, h.To, h.Title)), today.AddDays(-60), today);
        // A few sections have not marked today yet, so the daily report has something to chase.
        var lateSections = students.Select(s => s.SectionId).Distinct().OrderBy(id => id).Take(3).ToHashSet();
        var chronic = students.OrderBy(s => s.AdmissionNo).Skip(7).First().StudentId;
        var absentToday = new List<(Guid StudentId, string Name, string Father, string AdmNo, string? Mobile, string Label)>();

        for (var date = today.AddDays(-42); date <= today; date = date.AddDays(1))
        {
            if (date.DayOfWeek == DayOfWeek.Sunday || holidayMap.ContainsKey(date)) continue;
            foreach (var s in students.Where(s => s.AdmissionDate <= date))
            {
                if (date == today && lateSections.Contains(s.SectionId)) continue;
                var roll = Rng.NextDouble();
                var status = s.StudentId == chronic
                    ? roll < 0.22 ? AttendanceStatus.Absent : roll < 0.3 ? AttendanceStatus.Late : AttendanceStatus.Present
                    : roll < 0.035 ? AttendanceStatus.Absent : roll < 0.06 ? AttendanceStatus.Late : roll < 0.075 ? AttendanceStatus.Leave : AttendanceStatus.Present;
                db.StudentAttendance.Add(new StudentAttendance
                {
                    StudentId = s.StudentId, SessionId = ctx.ActiveSessionId, SectionId = s.SectionId, Date = date, Status = status,
                    Remarks = status == AttendanceStatus.Leave ? "Application received" : status == AttendanceStatus.Late ? "Came after assembly" : null,
                });
                if (date == today && status == AttendanceStatus.Absent) absentToday.Add((s.StudentId, s.FullName, s.FatherName, s.AdmissionNo, s.Mobile, s.Label));
            }
        }

        // Absence alerts for today wait in the outbox (no provider is configured in development).
        var school = sp.GetRequiredService<ICurrentSchool>();
        var template = SmsQueue.DefaultTemplates[0].Body;
        foreach (var a in absentToday)
        {
            if (SmsText.Mobile(a.Mobile) is not { } mobile) continue;
            var values = SmsQueue.SchoolValues(school);
            values["StudentName"] = a.Name;
            values["FatherName"] = a.Father;
            values["Class"] = a.Label;
            values["Date"] = SmsQueue.FormatDate(today);
            db.SmsOutbox.Add(SmsQueue.Message(mobile, SmsText.Render(template, values), SmsPurpose.AbsentAlert, clock.UtcNow, a.StudentId, SmsQueue.AbsentKey(a.StudentId, today)));
        }
        await db.SaveChangesAsync(ct);
    }
}
