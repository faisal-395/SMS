using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Security;
using SchoolMS.Domain.Academics;
using SchoolMS.Domain.Schools;
using SchoolMS.Domain.Staffing;
using SchoolMS.Infrastructure.Persistence;

namespace SchoolMS.Infrastructure.Seeding;

public static partial class DevSeeder
{
    private static async Task SeedModulesAsync(IServiceProvider sp, School school, CancellationToken ct)
    {
        var factory = sp.GetRequiredService<AppDbContextFactory>();
        var ctx = new SeedContext();
        await SeedAcademicsAsync(sp, factory, ctx, ct);
        await SeedStudentsAsync(sp, factory, school, ctx, ct);
        await SeedFeesAsync(sp, ctx, ct);
        await SeedAttendanceAsync(sp, ctx, ct);
        await SeedExamsAsync(sp, ctx, ct);
        await SeedPayrollAsync(sp, ct);
    }

    /// <summary>Ids created by earlier seeding steps, used by later ones.</summary>
    private sealed class SeedContext
    {
        public Guid ActiveSessionId;
        public Guid PreviousSessionId;
        public List<SchoolClass> Classes = [];
        public List<Section> Sections = [];
        public List<Subject> Subjects = [];
        public List<Staff> Teachers = [];
    }

    private static readonly Random Rng = new(20261218);

    private static async Task SeedAcademicsAsync(IServiceProvider sp, AppDbContextFactory factory, SeedContext ctx, CancellationToken ct)
    {
        await using var db = factory.CreateDbContext();

        var previous = new AcademicSession { Name = "2025-26", StartDate = new(2025, 4, 1), EndDate = new(2026, 3, 31) };
        var active = new AcademicSession { Name = "2026-27", StartDate = new(2026, 4, 1), EndDate = new(2027, 3, 31), IsActive = true };
        db.AcademicSessions.AddRange(previous, active);
        ctx.ActiveSessionId = active.Id;
        ctx.PreviousSessionId = previous.Id;

        string[] classNames = ["Playgroup", "Nursery", "Prep", "Class 1", "Class 2", "Class 3", "Class 4", "Class 5", "Class 6", "Class 7", "Class 8", "Class 9", "Class 10"];
        for (var i = 0; i < classNames.Length; i++)
        {
            var c = new SchoolClass { Name = classNames[i], DisplayOrder = i + 1 };
            c.Sections.Add(new Section { Name = "A", Capacity = 35 });
            if (i is 3 or 8) c.Sections.Add(new Section { Name = "B", Capacity = 35 });
            ctx.Classes.Add(c);
            ctx.Sections.AddRange(c.Sections);
        }
        db.Classes.AddRange(ctx.Classes);

        (string Name, string Code)[] subjects =
        [
            ("English", "ENG"), ("Urdu", "URD"), ("Mathematics", "MTH"), ("General Science", "SCI"), ("Islamiat", "ISL"),
            ("Social Studies", "SST"), ("Computer Science", "CS"), ("Nazra Quran", "NQ"), ("Drawing", "DRW"),
            ("Pakistan Studies", "PST"), ("Physics", "PHY"), ("Chemistry", "CHE"), ("Biology", "BIO"),
        ];
        ctx.Subjects = subjects.Select(s => new Subject { Name = s.Name, Code = s.Code }).ToList();
        db.Subjects.AddRange(ctx.Subjects);

        Subject S(string name) => ctx.Subjects.Single(s => s.Name == name);
        foreach (var c in ctx.Classes)
        {
            string[] names = c.DisplayOrder switch
            {
                <= 3 => ["English", "Urdu", "Mathematics", "Nazra Quran", "Drawing"],
                <= 8 => ["English", "Urdu", "Mathematics", "General Science", "Islamiat", "Social Studies", "Computer Science"],
                <= 11 => ["English", "Urdu", "Mathematics", "General Science", "Islamiat", "Social Studies", "Computer Science"],
                _ => ["English", "Urdu", "Mathematics", "Islamiat", "Pakistan Studies", "Physics", "Chemistry", "Biology"],
            };
            foreach (var n in names) db.ClassSubjects.Add(new ClassSubject { ClassId = c.Id, SubjectId = S(n).Id });
        }

        (string Name, string Father, string Qual, decimal Salary)[] teachers =
        [
            ("Ayesha Siddiqui", "Muhammad Siddiq", "M.A. English, B.Ed", 45000),
            ("Muhammad Usman", "Abdul Ghafoor", "M.Sc. Mathematics", 48000),
            ("Fatima Zahra", "Syed Ali Raza", "M.A. Urdu", 40000),
            ("Bilal Ahmed", "Mushtaq Ahmed", "M.Sc. Physics", 50000),
            ("Sana Javed", "Javed Iqbal", "M.Sc. Chemistry", 47000),
            ("Hafiz Abdul Rehman", "Abdul Majeed", "Shahadat-ul-Alamia", 35000),
            ("Rabia Noor", "Noor Muhammad", "B.Sc., B.Ed", 32000),
            ("Kashif Mehmood", "Sultan Mehmood", "BS Computer Science", 42000),
            ("Nadia Parveen", "Ghulam Rasool", "M.A. Islamiat", 36000),
            ("Asma Bibi", "Muhammad Ashraf", "F.A., PTC", 25000),
            ("Zubair Hussain", "Altaf Hussain", "M.Sc. Botany", 46000),
            ("Mehwish Akram", "Akram Khan", "M.A. History", 38000),
        ];
        var empNo = 0;
        foreach (var t in teachers)
        {
            ctx.Teachers.Add(new Staff
            {
                EmployeeNo = $"EMP-{++empNo:000}", FullName = t.Name, FatherName = t.Father, Qualification = t.Qual,
                Designation = "Teacher", BasicSalary = t.Salary, JoinDate = new DateOnly(2018 + empNo % 7, 1 + empNo % 12, 1),
                Mobile = $"03{Rng.Next(0, 5)}{Rng.Next(0, 10)}-{Rng.Next(1000000, 9999999)}",
                Cnic = $"35202-{Rng.Next(1000000, 9999999)}-{Rng.Next(1, 9)}", IsTeacher = true,
            });
        }
        db.Staff.AddRange(ctx.Teachers);
        db.Staff.AddRange(
            new Staff { EmployeeNo = $"EMP-{++empNo:000}", FullName = "Imran Qureshi", FatherName = "Nasir Qureshi", Designation = "Accountant", BasicSalary = 40000, JoinDate = new(2020, 7, 1), IsTeacher = false, Mobile = "0321-4567890" },
            new Staff { EmployeeNo = $"EMP-{++empNo:000}", FullName = "Shahid Masih", FatherName = "Yousaf Masih", Designation = "Peon", BasicSalary = 22000, JoinDate = new(2019, 3, 1), IsTeacher = false, Mobile = "0345-1122334" });

        // Class teachers and subject assignments, round-robin.
        var ti = 0;
        foreach (var section in ctx.Sections) section.ClassTeacherId = ctx.Teachers[ti++ % ctx.Teachers.Count].Id;
        await db.SaveChangesAsync(ct);

        var classSubjects = await db.ClassSubjects.AsNoTracking().ToListAsync(ct);
        ti = 0;
        foreach (var section in ctx.Sections)
        {
            foreach (var cs in classSubjects.Where(x => x.ClassId == section.ClassId))
            {
                var teacher = ctx.Teachers[ti++ % ctx.Teachers.Count];
                db.TeacherAssignments.Add(new TeacherAssignment { SessionId = active.Id, SectionId = section.Id, SubjectId = cs.SubjectId, StaffId = teacher.Id });
            }
        }
        await db.SaveChangesAsync(ct);

        // Two teacher logins for trying the teacher view.
        var identity = sp.GetRequiredService<IIdentityService>();
        var schoolId = sp.GetRequiredService<ICurrentSchool>().SchoolId;
        foreach (var (teacher, userName) in new[] { (ctx.Teachers[0], "ayesha"), (ctx.Teachers[1], "usman") })
        {
            var userId = await identity.CreateUserAsync(schoolId, userName, teacher.FullName, null, DevPassword, [Roles.Teacher], teacher.Id, ct);
            var tracked = await db.Staff.FirstAsync(s => s.Id == teacher.Id, ct);
            tracked.UserId = userId;
        }
        await db.SaveChangesAsync(ct);
    }
}
