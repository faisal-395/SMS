using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Academics;
using SchoolMS.Application.Common;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Students;

namespace SchoolMS.Application.Students;

public sealed class ImportRow
{
    public int RowNumber { get; init; }
    public required AdmissionModel Admission { get; init; }
    public string? ClassLabel { get; init; }
    public List<string> Errors { get; } = [];
    public bool IsValid => Errors.Count == 0;
}

public sealed record ImportPreview(Guid SessionId, IReadOnlyList<ImportRow> Rows)
{
    public int ValidCount => Rows.Count(r => r.IsValid);
    public int ErrorCount => Rows.Count(r => !r.IsValid);
}

/// <summary>Excel import of existing students (template → upload → validation preview → import), and export of the student list.</summary>
public sealed class StudentImportService(
    IAppDbContextFactory dbFactory,
    ICurrentUser user,
    IExcelService excel,
    StudentService students,
    LookupService lookups)
{
    public static readonly string[] Columns =
    [
        "Admission No", "Admission Date", "Student Name", "Father Name", "Gender", "Date of Birth", "B-Form No",
        "Religion", "Blood Group", "Address", "Previous School", "Class", "Section", "Roll No",
        "Guardian Name", "Guardian Relation", "Guardian CNIC", "Guardian Mobile", "Guardian WhatsApp", "Guardian Occupation",
    ];

    private static readonly string[] DateFormats = ["yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy", "dd.MM.yyyy", "dd-MMM-yyyy", "d MMM yyyy", "MM/dd/yyyy"];

    /// <summary>The student list as filtered on the Students page (same access rules), as an Excel file.</summary>
    public async Task<byte[]> ExportAsync(StudentFilter filter, CancellationToken ct = default)
    {
        var rows = new List<StudentListRow>();
        for (var page = 0; ; page++)
        {
            var result = await students.SearchAsync(filter, new PageRequest(page, 500), ct);
            rows.AddRange(result.Items);
            if (rows.Count >= result.TotalCount || result.Items.Count == 0) break;
        }
        return excel.Write(new ExcelSheet("Students",
            ["Adm. no", "Name", "Father", "Gender", "Class", "Section", "Roll", "Guardian mobile", "Family", "Status"],
            rows.Select(r => (IReadOnlyList<object?>)[r.AdmissionNo, r.FullName, r.FatherName, r.Gender.ToString(), r.ClassName, r.SectionName,
                r.RollNo, r.GuardianMobile, r.FamilyCode, r.Status.ToString()]),
            Title: "Students"));
    }

    public async Task<byte[]> BuildTemplateAsync(CancellationToken ct = default)
    {
        var classes = (await lookups.ClassesAsync(ct)).Select(c => c.Name).ToList();
        var sample = new object?[]
        {
            "", DateTime.Today.ToString("dd/MM/yyyy"), "Ali Hassan", "Muhammad Hassan", "Male", "15/03/2015", "35202-1234567-1",
            "Islam", "B+", "House 5, Street 2, Model Town", "City Grammar School", classes.FirstOrDefault() ?? "Class 1", "A", "",
            "Muhammad Hassan", "Father", "35202-7654321-3", "0300-1234567", "", "Shopkeeper",
        };
        var instructions = new List<IReadOnlyList<object?>>
        {
            new object?[] { "How to fill this template" },
            new object?[] { "• One row per student. Delete the sample row before importing." },
            new object?[] { "• Required: Student Name, Father Name, Gender, Class, Section, Guardian Name, Guardian Mobile." },
            new object?[] { "• Leave Admission No empty to generate one automatically; fill it to keep your existing numbers." },
            new object?[] { "• Dates: dd/MM/yyyy (e.g. 15/03/2015)." },
            new object?[] { "• Siblings: give them the same Guardian CNIC (or mobile) and they are grouped into one family." },
            new object?[] { "• Class must match a class name in SchoolMS: " + string.Join(", ", classes) },
        };
        return excel.Write(
            new ExcelSheet("Students", Columns, [sample], new Dictionary<int, IReadOnlyList<string>>
            {
                [4] = ["Male", "Female"],
                [7] = StudentLists.Religions,
                [8] = StudentLists.BloodGroups,
                [11] = classes,
                [15] = StudentLists.Relations,
            }),
            new ExcelSheet("Instructions", ["SchoolMS student import"], instructions));
    }

    public async Task<ImportPreview> PreviewAsync(Stream content, Guid sessionId, CancellationToken ct = default)
    {
        user.Demand(Permissions.Students.Import);
        IReadOnlyList<(int RowNumber, IReadOnlyDictionary<string, string?> Values)> raw;
        try { raw = excel.ReadFirstSheet(content); }
        catch (Exception ex) when (ex is not BusinessRuleException) { throw new BusinessRuleException("Could not read the file. Use the .xlsx template."); }

        var sections = await lookups.SectionsAsync(ct: ct);
        await using var db = dbFactory.Create();
        var existingNos = (await db.Students.Select(s => s.AdmissionNo).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var takenRolls = (await db.Enrollments.Where(e => e.SessionId == sessionId && e.RollNo != null)
            .Select(e => new { e.SectionId, e.RollNo }).ToListAsync(ct)).Select(x => (x.SectionId, x.RollNo!)).ToHashSet();
        var seenNos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var guardianValidator = new GuardianValidator();
        var studentValidator = new StudentEditValidator();

        var rows = new List<ImportRow>();
        foreach (var (rowNumber, v) in raw)
        {
            string? Get(string col) => v.TryGetValue(col, out var x) ? x.Clean() : null;
            if (Columns.All(c => Get(c) is null)) continue;

            var errors = new List<string>();
            var gender = ParseGender(Get("Gender"), errors);
            var model = new AdmissionModel
            {
                SessionId = sessionId,
                RollNo = Get("Roll No"),
                Student = new StudentEditModel
                {
                    AdmissionNo = Get("Admission No")?.ToUpperInvariant(),
                    AdmissionDate = ParseDate(Get("Admission Date"), "Admission Date", errors) ?? DateOnly.FromDateTime(DateTime.Today),
                    FullName = Get("Student Name") ?? "",
                    FatherName = Get("Father Name") ?? "",
                    Gender = gender,
                    DateOfBirth = ParseDate(Get("Date of Birth"), "Date of Birth", errors),
                    BFormNo = Get("B-Form No"),
                    Religion = Get("Religion"),
                    BloodGroup = Get("Blood Group")?.ToUpperInvariant(),
                    Address = Get("Address"),
                    PreviousSchool = Get("Previous School"),
                },
                Guardian = new GuardianModel
                {
                    Name = Get("Guardian Name") ?? Get("Father Name") ?? "",
                    Relation = Get("Guardian Relation") ?? "Father",
                    Cnic = Get("Guardian CNIC"),
                    Mobile = Get("Guardian Mobile"),
                    WhatsApp = Get("Guardian WhatsApp"),
                    Occupation = Get("Guardian Occupation"),
                    Address = Get("Address"),
                },
            };

            var className = Get("Class");
            var sectionName = Get("Section") ?? "A";
            var section = className is null ? null : sections.FirstOrDefault(s =>
                (s.ClassName.Equals(className, StringComparison.OrdinalIgnoreCase) || s.ClassName.Equals("Class " + className, StringComparison.OrdinalIgnoreCase))
                && s.SectionName.Equals(sectionName, StringComparison.OrdinalIgnoreCase));
            if (className is null) errors.Add("Class is required.");
            else if (section is null) errors.Add($"Class '{className}' section '{sectionName}' does not exist.");
            else model.SectionId = section.Id;

            errors.AddRange(studentValidator.Validate(model.Student).Errors.Select(e => e.ErrorMessage));
            errors.AddRange(guardianValidator.Validate(model.Guardian).Errors.Select(e => e.ErrorMessage));

            if (model.Student.AdmissionNo is { } no)
            {
                if (existingNos.Contains(no)) errors.Add($"Admission no. {no} already exists.");
                else if (!seenNos.Add(no)) errors.Add($"Admission no. {no} appears twice in the file.");
            }
            if (model.RollNo is { } roll && section is not null && !takenRolls.Add((section.Id, roll)))
                errors.Add($"Roll no. {roll} is already used in {section.Label}.");

            var row = new ImportRow { RowNumber = rowNumber, Admission = model, ClassLabel = section?.Label ?? className };
            row.Errors.AddRange(errors.Distinct());
            rows.Add(row);
        }

        if (rows.Count == 0) throw new BusinessRuleException("The file has no student rows.");
        return new ImportPreview(sessionId, rows);
    }

    /// <summary>Imports the valid rows in one transaction. Rows sharing a guardian CNIC/mobile become one family.</summary>
    public async Task<int> ImportAsync(ImportPreview preview, CancellationToken ct = default)
    {
        user.Demand(Permissions.Students.Import);
        var valid = preview.Rows.Where(r => r.IsValid).ToList();
        if (valid.Count == 0) throw new BusinessRuleException("There are no valid rows to import.");

        await using var db = dbFactory.Create();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await students.EnsureCapacityForAsync(db, valid.Count, ct);

        foreach (var row in valid)
        {
            var g = row.Admission.Guardian;
            var cnic = Validation.NormaliseCnic(g.Cnic);
            var mobile = Validation.NormaliseMobile(g.Mobile);
            row.Admission.ExistingFamilyId = await db.Guardians
                .Where(x => (cnic != null && x.Cnic == cnic) || (cnic == null && x.Mobile == mobile))
                .Select(x => (Guid?)x.FamilyId).FirstOrDefaultAsync(ct);
            await students.CreateStudentAsync(db, row.Admission, ct);
            await db.SaveChangesAsync(ct);
        }

        await tx.CommitAsync(ct);
        return valid.Count;
    }

    private static Gender ParseGender(string? value, List<string> errors)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "m" or "male" or "boy": return Gender.Male;
            case "f" or "female" or "girl": return Gender.Female;
            default:
                errors.Add("Gender must be Male or Female.");
                return Gender.Male;
        }
    }

    private static DateOnly? ParseDate(string? value, string column, List<string> errors)
    {
        if (value is null) return null;
        if (DateOnly.TryParseExact(value, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return d;
        if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)) return DateOnly.FromDateTime(dt);
        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var serial) && serial is > 1 and < 80000)
            return DateOnly.FromDateTime(DateTime.FromOADate(serial));
        errors.Add($"{column} '{value}' is not a valid date (use dd/MM/yyyy).");
        return null;
    }
}
