using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Fees;

namespace SchoolMS.Application.Fees;

/// <summary>Fee heads, class-wise fee structure, fee settings and per-student concessions.</summary>
public sealed class FeeSetupService(
    IAppDbContextFactory dbFactory,
    ICurrentUser user,
    IValidator<FeeHeadModel> headValidator,
    IValidator<FeeSettingsModel> settingsValidator,
    IValidator<ConcessionModel> concessionValidator)
{
    public static readonly (string Name, FeeFrequency Frequency, string? Months, bool Sibling)[] StandardHeads =
    [
        ("Tuition Fee", FeeFrequency.Monthly, null, true),
        ("Admission Fee", FeeFrequency.OneTime, null, false),
        ("Annual Charges", FeeFrequency.Annual, null, false),
        ("Exam Fee", FeeFrequency.CustomMonths, "10,3", false),
        ("Computer Lab Fee", FeeFrequency.Monthly, null, false),
        ("Transport Fee", FeeFrequency.Monthly, null, false),
    ];

    // ---- Heads ----

    public async Task<IReadOnlyList<FeeHeadRow>> ListHeadsAsync(bool activeOnly = false, CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        return await db.FeeHeads.AsNoTracking().Where(h => !activeOnly || h.IsActive)
            .OrderBy(h => h.DisplayOrder).ThenBy(h => h.Name)
            .Select(h => new FeeHeadRow(h.Id, h.Name, h.Frequency, h.Months, h.SiblingDiscount, h.IsActive, h.DisplayOrder))
            .ToListAsync(ct);
    }

    public async Task<Guid> SaveHeadAsync(FeeHeadModel model, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.Setup);
        await headValidator.ValidateAndThrowAsync(model, ct);
        await using var db = dbFactory.Create();
        var name = model.Name.Trim();
        if (await db.FeeHeads.AnyAsync(h => h.Name.ToLower() == name.ToLower() && h.Id != model.Id, ct))
            throw new BusinessRuleException($"A fee head called '{name}' already exists.");

        var head = model.Id is { } id
            ? await db.FeeHeads.FirstOrDefaultAsync(h => h.Id == id, ct) ?? throw new NotFoundException("Fee head")
            : db.FeeHeads.Add(new FeeHead { DisplayOrder = await db.FeeHeads.Select(h => (int?)h.DisplayOrder).MaxAsync(ct) + 1 ?? 1 }).Entity;
        head.Name = name;
        head.Frequency = model.Frequency;
        head.Months = model.Frequency is FeeFrequency.CustomMonths or FeeFrequency.Annual && model.Months.Count > 0
            ? string.Join(",", model.Months.Distinct().Order()) : null;
        head.SiblingDiscount = model.SiblingDiscount;
        head.IsActive = model.IsActive;
        await db.SaveChangesAsync(ct);
        return head.Id;
    }

    public async Task<int> AddStandardHeadsAsync(CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.Setup);
        await using var db = dbFactory.Create();
        var existing = (await db.FeeHeads.Select(h => h.Name.ToLower()).ToListAsync(ct)).ToHashSet();
        var order = await db.FeeHeads.Select(h => (int?)h.DisplayOrder).MaxAsync(ct) ?? 0;
        var added = 0;
        foreach (var (name, freq, months, sibling) in StandardHeads)
        {
            if (existing.Contains(name.ToLower())) continue;
            db.FeeHeads.Add(new FeeHead { Name = name, Frequency = freq, Months = months, SiblingDiscount = sibling, DisplayOrder = ++order });
            added++;
        }
        await db.SaveChangesAsync(ct);
        return added;
    }

    public async Task DeleteHeadAsync(Guid id, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.Setup);
        await using var db = dbFactory.Create();
        var head = await db.FeeHeads.FirstOrDefaultAsync(h => h.Id == id, ct) ?? throw new NotFoundException("Fee head");
        if (await db.FeeVoucherLines.AnyAsync(l => l.FeeHeadId == id, ct) || await db.Concessions.AnyAsync(c => c.FeeHeadId == id, ct))
            throw new BusinessRuleException("This head is already used on vouchers or concessions. Mark it inactive instead.");
        foreach (var s in await db.FeeStructures.Where(s => s.FeeHeadId == id).ToListAsync(ct)) db.FeeStructures.Remove(s);
        db.FeeHeads.Remove(head);
        await db.SaveChangesAsync(ct);
    }

    // ---- Structure ----

    public async Task<FeeStructureGrid> GetStructureAsync(Guid sessionId, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.View);
        await using var db = dbFactory.Create();
        var heads = await db.FeeHeads.AsNoTracking().Where(h => h.IsActive).OrderBy(h => h.DisplayOrder)
            .Select(h => new FeeHeadRow(h.Id, h.Name, h.Frequency, h.Months, h.SiblingDiscount, h.IsActive, h.DisplayOrder)).ToListAsync(ct);
        var amounts = await db.FeeStructures.AsNoTracking().Where(s => s.SessionId == sessionId)
            .Select(s => new { s.ClassId, s.FeeHeadId, s.Amount }).ToListAsync(ct);
        var classes = await db.Classes.AsNoTracking().OrderBy(c => c.DisplayOrder).Select(c => new { c.Id, c.Name }).ToListAsync(ct);
        var rows = classes.Select(c => new StructureClassRow
        {
            ClassId = c.Id, ClassName = c.Name,
            Amounts = heads.ToDictionary(h => h.Id, h => amounts.FirstOrDefault(a => a.ClassId == c.Id && a.FeeHeadId == h.Id)?.Amount),
        }).ToList();
        return new FeeStructureGrid(sessionId, heads, rows);
    }

    public async Task SaveStructureAsync(Guid sessionId, IEnumerable<StructureClassRow> rows, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.Setup);
        await using var db = dbFactory.Create();
        var existing = await db.FeeStructures.Where(s => s.SessionId == sessionId).ToListAsync(ct);
        foreach (var row in rows)
        foreach (var (headId, amount) in row.Amounts)
        {
            if (amount < 0) throw new BusinessRuleException($"{row.ClassName}: amounts cannot be negative.");
            var current = existing.FirstOrDefault(s => s.ClassId == row.ClassId && s.FeeHeadId == headId);
            var value = amount is null or 0 ? (decimal?)null : Money.Round(amount.Value);
            if (value is null)
            {
                if (current is not null) db.FeeStructures.Remove(current);
            }
            else if (current is null)
                db.FeeStructures.Add(new FeeStructure { SessionId = sessionId, ClassId = row.ClassId, FeeHeadId = headId, Amount = value.Value });
            else if (current.Amount != value)
                current.Amount = value.Value;
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Copies one session's structure to another, optionally increased by a percentage (rounded to Rs 10).</summary>
    public async Task<int> CopyStructureAsync(Guid fromSessionId, Guid toSessionId, decimal increasePercent, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.Setup);
        if (fromSessionId == toSessionId) throw new BusinessRuleException("Choose two different sessions.");
        await using var db = dbFactory.Create();
        if (await db.FeeStructures.AnyAsync(s => s.SessionId == toSessionId, ct))
            throw new BusinessRuleException("The target session already has a fee structure. Edit it instead.");
        var source = await db.FeeStructures.AsNoTracking().Where(s => s.SessionId == fromSessionId).ToListAsync(ct);
        foreach (var s in source)
        {
            var amount = s.Amount * (1 + increasePercent / 100m);
            db.FeeStructures.Add(new FeeStructure
            {
                SessionId = toSessionId, ClassId = s.ClassId, FeeHeadId = s.FeeHeadId,
                Amount = increasePercent == 0 ? s.Amount : Math.Round(amount / 10m, MidpointRounding.AwayFromZero) * 10m,
            });
        }
        await db.SaveChangesAsync(ct);
        return source.Count;
    }

    // ---- Settings ----

    public async Task<FeeSettingsModel> GetSettingsAsync(CancellationToken ct = default)
    {
        await using var db = dbFactory.Create();
        var s = await FeeQueries.SettingsAsync(db, ct);
        return new FeeSettingsModel
        {
            DueDay = s.DueDay, LateFineKind = s.LateFineKind, LateFineAmount = s.LateFineAmount, LateFineCap = s.LateFineCap,
            BankName = s.BankName, AccountTitle = s.AccountTitle, AccountNo = s.AccountNo, VoucherNote = s.VoucherNote,
            SiblingRuleEnabled = s.SiblingRuleEnabled, SecondChildPercent = s.SecondChildPercent, ThirdChildPercent = s.ThirdChildPercent,
            FamilyVouchers = s.FamilyVouchers,
        };
    }

    public async Task SaveSettingsAsync(FeeSettingsModel m, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.Setup);
        await settingsValidator.ValidateAndThrowAsync(m, ct);
        await using var db = dbFactory.Create();
        var s = await db.FeeSettings.FirstOrDefaultAsync(ct) ?? db.FeeSettings.Add(new FeeSettings()).Entity;
        s.DueDay = m.DueDay;
        s.LateFineKind = m.LateFineKind;
        s.LateFineAmount = m.LateFineAmount;
        s.LateFineCap = m.LateFineCap;
        s.BankName = m.BankName.Clean();
        s.AccountTitle = m.AccountTitle.Clean();
        s.AccountNo = m.AccountNo.Clean();
        s.VoucherNote = m.VoucherNote.Clean();
        s.SiblingRuleEnabled = m.SiblingRuleEnabled;
        s.SecondChildPercent = m.SecondChildPercent;
        s.ThirdChildPercent = m.ThirdChildPercent;
        s.FamilyVouchers = m.FamilyVouchers;
        await db.SaveChangesAsync(ct);
    }

    // ---- Concessions ----

    public async Task<IReadOnlyList<ConcessionRow>> ListConcessionsAsync(Guid? studentId = null, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.View);
        await using var db = dbFactory.Create();
        var sessionId = await db.AcademicSessions.Where(s => s.IsActive).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
        return await db.Concessions.AsNoTracking()
            .Where(c => studentId == null || c.StudentId == studentId)
            .OrderBy(c => c.Student!.FullName).ThenBy(c => c.FeeHead!.DisplayOrder)
            .Select(c => new ConcessionRow(c.Id, c.StudentId, c.Student!.AdmissionNo, c.Student.FullName,
                c.Student.Enrollments.Where(e => e.SessionId == sessionId).Select(e => e.Section!.Class!.Name + " - " + e.Section.Name).FirstOrDefault(),
                c.FeeHeadId, c.FeeHead!.Name, c.Kind, c.Value, c.Reason, c.Note, c.ValidUntil))
            .ToListAsync(ct);
    }

    public async Task<Guid> SaveConcessionAsync(ConcessionModel m, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.Setup);
        await concessionValidator.ValidateAndThrowAsync(m, ct);
        await using var db = dbFactory.Create();
        if (await db.Concessions.AnyAsync(c => c.StudentId == m.StudentId && c.FeeHeadId == m.FeeHeadId && c.Id != m.Id, ct))
            throw new BusinessRuleException("This student already has a concession on that fee head. Edit it instead.");
        var c = m.Id is { } id
            ? await db.Concessions.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Concession")
            : db.Concessions.Add(new Concession { StudentId = m.StudentId }).Entity;
        c.FeeHeadId = m.FeeHeadId;
        c.Kind = m.Kind;
        c.Value = m.Value;
        c.Reason = m.Reason;
        c.Note = m.Note.Clean();
        c.ValidUntil = m.ValidUntil;
        await db.SaveChangesAsync(ct);
        return c.Id;
    }

    public async Task DeleteConcessionAsync(Guid id, CancellationToken ct = default)
    {
        user.Demand(Permissions.Fees.Setup);
        await using var db = dbFactory.Create();
        var c = await db.Concessions.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Concession");
        db.Concessions.Remove(c);
        await db.SaveChangesAsync(ct);
    }
}
