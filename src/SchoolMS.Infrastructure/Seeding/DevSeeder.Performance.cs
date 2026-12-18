using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Fees;
using SchoolMS.Domain.Students;
using SchoolMS.Infrastructure.Persistence;

namespace SchoolMS.Infrastructure.Seeding;

public static partial class DevSeeder
{
    /// <summary>
    /// Development only: tops the school up to <paramref name="targetStudents"/> active students and bills
    /// all twelve months of the session (2,000 students → 24,000 vouchers), with monthly payments up to
    /// today. Used for the Phase 9 performance check. Enable with DevSeed:PerfStudents=2000.
    /// </summary>
    public static async Task SeedPerformanceDataAsync(this IServiceProvider services, int targetStudents, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("DevSeeder");
        var user = new SeedUser("accountant");
        var factory = ActivatorUtilities.CreateInstance<AppDbContextFactory>(sp, user);
        var sequences = sp.GetRequiredService<ISequenceGenerator>();
        var clock = sp.GetRequiredService<IClock>();
        var rng = new Random(2000);

        Guid sessionId;
        DateOnly sessionStart, sessionEnd;
        List<(Guid Id, int Order)> sections;
        int existing;
        string prefix;
        await using (var db = factory.CreateDbContext())
        {
            var session = await db.AcademicSessions.AsNoTracking().SingleAsync(s => s.IsActive, ct);
            (sessionId, sessionStart, sessionEnd) = (session.Id, session.StartDate, session.EndDate);
            sections = (await db.Sections.AsNoTracking().Select(s => new { s.Id, s.Class!.DisplayOrder }).ToListAsync(ct))
                .Select(s => (s.Id, s.DisplayOrder)).ToList();
            existing = await db.Students.CountAsync(s => s.Status == StudentStatus.Active, ct);
            prefix = (await db.Schools.AsNoTracking().FirstAsync(ct)).AdmissionNoPrefix ?? "";
        }
        if (existing >= targetStudents) return;

        var watch = Stopwatch.StartNew();
        logger.LogInformation("Performance seed: adding {Count} students…", targetStudents - existing);
        var rolls = new Dictionary<Guid, int>();
        for (var added = existing; added < targetStudents;)
        {
            await using var db = factory.CreateDbContext();
            for (var i = 0; i < 250 && added < targetStudents; i++, added++)
            {
                var father = FatherNames[rng.Next(FatherNames.Length)];
                var isGirl = rng.Next(2) == 0;
                var first = isGirl ? GirlNames[rng.Next(GirlNames.Length)] : BoyNames[rng.Next(BoyNames.Length)];
                var name = first.Contains(' ') ? first : $"{first} {father.Split(' ')[^1]}";
                var family = new Family { Code = $"FAM-{await sequences.NextAsync(db, SequenceKeys.Family, ct):0000}" };
                var guardian = new Guardian
                {
                    Family = family, Name = father, Relation = "Father", Mobile = $"03{rng.Next(0, 5)}{rng.Next(10000000, 99999999)}",
                    Address = $"House {rng.Next(1, 900)}, {Streets[rng.Next(Streets.Length)]}, Lahore",
                };
                var (sectionId, order) = sections[rng.Next(sections.Count)];
                var student = new Student
                {
                    AdmissionNo = $"{prefix}{await sequences.NextAsync(db, SequenceKeys.Admission, ct):0000}",
                    AdmissionDate = sessionStart.AddDays(-rng.Next(0, 1500)),
                    FullName = name, FatherName = father, Gender = isGirl ? Gender.Female : Gender.Male,
                    DateOfBirth = new DateOnly(2023 - order, rng.Next(1, 13), rng.Next(1, 28)),
                    Address = guardian.Address, Family = family, Guardian = guardian,
                };
                rolls[sectionId] = rolls.GetValueOrDefault(sectionId, 100) + 1;
                db.Families.Add(family);
                db.Guardians.Add(guardian);
                db.Students.Add(student);
                db.Enrollments.Add(new Enrollment { Student = student, SessionId = sessionId, SectionId = sectionId, RollNo = rolls[sectionId].ToString() });
            }
            await db.SaveChangesAsync(ct);
        }
        logger.LogInformation("Performance seed: students added in {Seconds:0.0}s", watch.Elapsed.TotalSeconds);

        var vouchers = new VoucherService(factory, user, sequences, clock, new ChargeValidator());
        var collection = new FeeCollectionService(factory, user, sequences, clock, new PaymentValidator());
        var today = clock.Today;
        for (var month = sessionStart; month <= sessionEnd; month = month.AddMonths(1))
        {
            watch.Restart();
            var result = await vouchers.GenerateAsync(new GenerateRequest(sessionId, month), ct);
            logger.LogInformation("Performance seed: {Month:MMM yyyy} vouchers {Created} created in {Seconds:0.0}s", month, result.Created, watch.Elapsed.TotalSeconds);
        }

        // Most families pay every month before the due date; about one in eight lets it run up.
        List<Guid> students;
        await using (var db = factory.CreateDbContext())
            students = await db.Students.AsNoTracking().Where(s => s.Status == StudentStatus.Active && !db.Payments.Any(p => p.StudentId == s.Id))
                .Select(s => s.Id).ToListAsync(ct);
        watch.Restart();
        var payments = 0;
        for (var month = sessionStart; month <= today; month = month.AddMonths(1))
        {
            var date = FeeCalculator.DueDate(month, 10).AddDays(-rng.Next(0, 6));
            if (date > today) break;
            for (var i = 0; i < students.Count; i++)
            {
                var id = students[i];
                if (i % 8 == 3) continue;
                var account = await collection.GetAccountAsync(id, false, date, ct);
                // Pay this month's voucher (and anything older), not the months billed in advance.
                var amount = account.Vouchers.Where(v => v.Month <= month).Sum(v => v.Balance + v.FinePreview);
                if (amount <= 0) continue;
                await collection.CollectAsync(new PaymentRequest { StudentId = id, Amount = amount, Date = date }, ct);
                payments++;
            }
        }
        logger.LogInformation("Performance seed: {Payments} payments in {Seconds:0.0}s", payments, watch.Elapsed.TotalSeconds);
    }
}
