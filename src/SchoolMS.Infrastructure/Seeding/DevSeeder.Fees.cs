using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Fees;
using SchoolMS.Domain.Fees;
using SchoolMS.Domain.Students;
using SchoolMS.Infrastructure.Persistence;

namespace SchoolMS.Infrastructure.Seeding;

public static partial class DevSeeder
{
    /// <summary>Runs seeding as a named user with every permission (services check permissions).</summary>
    private sealed class SeedUser(string userName) : ICurrentUser
    {
        public Guid? UserId => null;
        public string UserName => userName;
        public bool IsAuthenticated => true;
        public Guid? StaffId => null;
        public bool IsInRole(string role) => role == Application.Security.Roles.Admin;
        public bool HasPermission(string permission) => true;
    }

    /// <summary>Fee heads, structure, settings, a few concessions, vouchers for the session so far, and payments.</summary>
    private static async Task SeedFeesAsync(IServiceProvider sp, SeedContext ctx, CancellationToken ct)
    {
        var user = new SeedUser("accountant");
        var factory = ActivatorUtilities.CreateInstance<AppDbContextFactory>(sp, user);
        var clock = sp.GetRequiredService<IClock>();

        await using (var db = factory.CreateDbContext())
        {
            var heads = new[]
            {
                new FeeHead { Name = "Tuition Fee", Frequency = FeeFrequency.Monthly, SiblingDiscount = true, DisplayOrder = 1 },
                new FeeHead { Name = "Admission Fee", Frequency = FeeFrequency.OneTime, DisplayOrder = 2 },
                new FeeHead { Name = "Annual Charges", Frequency = FeeFrequency.Annual, DisplayOrder = 3 },
                new FeeHead { Name = "Exam Fee", Frequency = FeeFrequency.CustomMonths, Months = "3,10", DisplayOrder = 4 },
                new FeeHead { Name = "Computer Lab Fee", Frequency = FeeFrequency.Monthly, DisplayOrder = 5 },
                new FeeHead { Name = "Transport Fee", Frequency = FeeFrequency.Monthly, DisplayOrder = 6, IsActive = false },
            };
            db.FeeHeads.AddRange(heads);

            foreach (var (sessionId, factor) in new[] { (ctx.ActiveSessionId, 1.0m), (ctx.PreviousSessionId, 0.9m) })
            {
                for (var i = 0; i < ctx.Classes.Count; i++)
                {
                    var tuition = i switch { < 3 => 2500m, < 8 => 3000m + (i - 3) * 150m, < 11 => 4000m + (i - 8) * 250m, _ => 5000m };
                    void Add(FeeHead h, decimal amount) => db.FeeStructures.Add(new FeeStructure
                    {
                        SessionId = sessionId, ClassId = ctx.Classes[i].Id, FeeHead = h, Amount = Math.Round(amount * factor / 10m) * 10m,
                    });
                    Add(heads[0], tuition);
                    Add(heads[1], i < 3 ? 4000 : 6000);
                    Add(heads[2], 3000);
                    Add(heads[3], i < 3 ? 500 : 800);
                    if (i >= 5) Add(heads[4], 500);
                }
            }

            db.FeeSettings.Add(new FeeSettings
            {
                DueDay = 10, LateFineKind = LateFineKind.PerDay, LateFineAmount = 20, LateFineCap = 300,
                BankName = "Meezan Bank, Gulberg III Branch", AccountTitle = "Al-Noor Model School", AccountNo = "0201-0104567890",
                VoucherNote = "Fee once paid is not refundable. Please keep the student copy safe.",
                SiblingRuleEnabled = true, SecondChildPercent = 10, ThirdChildPercent = 20,
            });

            var students = await db.Enrollments.Where(e => e.SessionId == ctx.ActiveSessionId && e.Student!.Status == StudentStatus.Active)
                .OrderBy(e => e.Student!.AdmissionNo).Select(e => e.StudentId).ToListAsync(ct);
            db.Concessions.Add(new Concession { StudentId = students[4], FeeHead = heads[0], Kind = ConcessionKind.Percentage, Value = 50, Reason = ConcessionReason.StaffChild, Note = "Child of Ms. Ayesha (teacher)" });
            db.Concessions.Add(new Concession { StudentId = students[11], FeeHead = heads[0], Kind = ConcessionKind.Percentage, Value = 100, Reason = ConcessionReason.Orphan });
            db.Concessions.Add(new Concession { StudentId = students[20], FeeHead = heads[0], Kind = ConcessionKind.Fixed, Value = 1000, Reason = ConcessionReason.Merit, Note = "1st position, annual exam", ValidUntil = new DateOnly(2027, 3, 31) });
            await db.SaveChangesAsync(ct);
        }

        var sequences = sp.GetRequiredService<ISequenceGenerator>();
        var vouchers = new VoucherService(factory, user, sequences, clock, new ChargeValidator());
        var collection = new FeeCollectionService(factory, user, sequences, clock, new PaymentValidator());

        var today = clock.Today;
        var sessionStart = new DateOnly(2026, 4, 1);
        var lastMonth = FeeCalculator.MonthStart(today) > new DateOnly(2027, 3, 1) ? new DateOnly(2027, 3, 1) : FeeCalculator.MonthStart(today);
        if (lastMonth < sessionStart) return;

        List<Guid> studentIds;
        await using (var db = factory.CreateDbContext())
            studentIds = await db.Enrollments.Where(e => e.SessionId == ctx.ActiveSessionId && e.Student!.Status == StudentStatus.Active)
                .OrderBy(e => e.Student!.AdmissionNo).Select(e => e.StudentId).ToListAsync(ct);

        for (var month = sessionStart; month <= lastMonth; month = month.AddMonths(1))
        {
            await vouchers.GenerateAsync(new GenerateRequest(ctx.ActiveSessionId, month), ct);
            var monthsBack = (lastMonth.Year - month.Year) * 12 + lastMonth.Month - month.Month;
            var due = FeeCalculator.DueDate(month, 10);
            for (var i = 0; i < studentIds.Count; i++)
            {
                var chronic = i % 9 == 4;                       // a few families that have stopped paying
                if (chronic && monthsBack <= 2) continue;
                var payChance = monthsBack switch { 0 => 0.45, 1 => 0.85, _ => 0.96 };
                if (Rng.NextDouble() > payChance) continue;

                var late = Rng.NextDouble() < 0.15;
                var date = late ? due.AddDays(Rng.Next(2, 20)) : due.AddDays(-Rng.Next(0, 9));
                if (date > today) continue;
                var account = await collection.GetAccountAsync(studentIds[i], false, date, ct);
                if (account.Payable <= 0) continue;
                var amount = Rng.NextDouble() < 0.1 ? Math.Round(account.Payable / 2 / 100) * 100 : account.Payable;
                if (amount <= 0) continue;
                var method = Rng.NextDouble() switch { < 0.7 => PaymentMethod.Cash, < 0.85 => PaymentMethod.Bank, < 0.95 => PaymentMethod.JazzCash, _ => PaymentMethod.Easypaisa };
                await collection.CollectAsync(new PaymentRequest
                {
                    StudentId = studentIds[i], Amount = amount, Date = date, Method = method,
                    Reference = method == PaymentMethod.Cash ? null : $"TRX{Rng.Next(100000, 999999)}",
                }, ct);
            }
        }
    }
}
