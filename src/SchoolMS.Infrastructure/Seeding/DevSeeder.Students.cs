using Microsoft.Extensions.DependencyInjection;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Students;
using SchoolMS.Domain.Schools;
using SchoolMS.Domain.Students;
using SchoolMS.Infrastructure.Persistence;

namespace SchoolMS.Infrastructure.Seeding;

public static partial class DevSeeder
{
    private static readonly string[] BoyNames =
    [
        "Muhammad Ali", "Ahmed Raza", "Hassan Ahmed", "Usman Tariq", "Bilal Hussain", "Hamza Iqbal", "Abdullah Khan", "Zain Abbas",
        "Ibrahim Malik", "Faizan Shah", "Saad Mehmood", "Ayaan Qureshi", "Arham Butt", "Huzaifa Chaudhry", "Talha Javed", "Rayyan Siddiqui",
        "Haris Nawaz", "Danish Akram", "Moiz Farooq", "Shayan Aslam", "Umar Sheikh", "Fahad Rasheed", "Junaid Anwar", "Hammad Yousaf",
    ];

    private static readonly string[] GirlNames =
    [
        "Ayesha Siddiqa", "Fatima Zahra", "Maryam Noor", "Zainab Bibi", "Hira Khan", "Iqra Batool", "Amna Riaz", "Aleena Fatima",
        "Hania Amir", "Eman Shahid", "Laiba Arshad", "Mahnoor Saleem", "Anaya Kashif", "Areeba Zafar", "Khadija Imran", "Noor ul Ain",
        "Sana Waheed", "Rida Naveed", "Minahil Asif", "Haleema Sadia", "Inaya Rauf", "Dua Fatima",
    ];

    private static readonly string[] FatherNames =
    [
        "Muhammad Aslam", "Tariq Mehmood", "Iqbal Hussain", "Khalid Javed", "Imran Ahmed", "Shahid Iqbal", "Rashid Ali", "Naveed Akhtar",
        "Arshad Mahmood", "Zafar Iqbal", "Kashif Raza", "Asif Nawaz", "Amir Sohail", "Waheed Anjum", "Saleem Akhtar", "Riaz Ahmed",
        "Nadeem Abbas", "Farooq Azam", "Javed Akram", "Sohail Anwar", "Rauf Qureshi", "Yousaf Butt", "Anwar Shah", "Akram Chaudhry",
        "Mehmood ul Hassan", "Abdul Rehman", "Ghulam Mustafa", "Shafqat Ali", "Pervaiz Elahi", "Nasir Jamil", "Zubair Siddiqui", "Hafeez Ullah",
    ];

    private static readonly string[] Occupations = ["Shopkeeper", "Government employee", "Teacher", "Farmer", "Driver", "Engineer", "Doctor", "Businessman", "Banker", "Overseas (Saudi Arabia)"];
    private static readonly string[] Streets = ["Mohalla Islampura", "Gulshan Colony", "Model Town", "Satellite Town", "Madina Town", "Allama Iqbal Town", "Peoples Colony", "Officers Colony"];

    /// <summary>About 50 students in ~32 families, enrolled in the active session (older ones also in the previous one), plus one withdrawal.</summary>
    private static async Task SeedStudentsAsync(IServiceProvider sp, AppDbContextFactory factory, School school, SeedContext ctx, CancellationToken ct)
    {
        await using var db = factory.CreateDbContext();
        var sequences = sp.GetRequiredService<ISequenceGenerator>();
        var today = new DateOnly(2026, 12, 1);
        var rolls = new Dictionary<(Guid, Guid), int>();
        string NextRoll(Guid session, Guid section)
        {
            var key = (session, section);
            rolls[key] = rolls.GetValueOrDefault(key) + 1;
            return rolls[key].ToString();
        }

        int boy = 0, girl = 0;
        var students = new List<(Student Student, int ClassIndex, Guid SectionId)>();
        for (var f = 0; f < FatherNames.Length; f++)
        {
            var father = FatherNames[f];
            var family = new Family { Code = $"FAM-{await sequences.NextAsync(db, SequenceKeys.Family, ct):0000}" };
            var guardian = new Guardian
            {
                Family = family, Name = father, Relation = "Father",
                Cnic = $"3520{Rng.Next(1, 9)}-{Rng.Next(1000000, 9999999)}-{Rng.Next(1, 9)}",
                Mobile = $"03{Rng.Next(0, 5)}{Rng.Next(10000000, 99999999)}",
                Occupation = Occupations[f % Occupations.Length],
                Address = $"House {Rng.Next(1, 400)}, {Streets[f % Streets.Length]}, Lahore",
            };
            if (f % 3 == 0) guardian.WhatsApp = guardian.Mobile;
            db.Families.Add(family);
            db.Guardians.Add(guardian);

            // Every third family has two children, every fifth three.
            var children = f % 5 == 0 ? 3 : f % 3 == 0 ? 2 : 1;
            var classIndex = Rng.Next(0, ctx.Classes.Count);
            for (var c = 0; c < children; c++)
            {
                var isGirl = Rng.Next(2) == 0;
                var first = isGirl ? GirlNames[girl++ % GirlNames.Length] : BoyNames[boy++ % BoyNames.Length];
                var surname = father.Split(' ')[^1];
                var name = first.Contains(' ') ? first : $"{first} {surname}";
                var ci = Math.Clamp(classIndex - c * 2, 0, ctx.Classes.Count - 1);
                var cls = ctx.Classes[ci];
                var section = cls.Sections[Rng.Next(cls.Sections.Count)];
                var age = 3 + ci;
                var student = new Student
                {
                    AdmissionNo = $"{school.AdmissionNoPrefix}{await sequences.NextAsync(db, SequenceKeys.Admission, ct):0000}",
                    AdmissionDate = new DateOnly(2026 - Math.Min(ci, 5), 4, Rng.Next(1, 25)),
                    FullName = name, FatherName = father, Gender = isGirl ? Gender.Female : Gender.Male,
                    DateOfBirth = new DateOnly(today.Year - age - 1, Rng.Next(1, 13), Rng.Next(1, 28)),
                    BFormNo = $"35202-{Rng.Next(1000000, 9999999)}-{Rng.Next(1, 9)}",
                    Religion = f == 7 ? "Christianity" : "Islam",
                    BloodGroup = StudentLists.BloodGroups[Rng.Next(StudentLists.BloodGroups.Length)],
                    Address = guardian.Address, Family = family, Guardian = guardian,
                };
                db.Students.Add(student);
                students.Add((student, ci, section.Id));
            }
        }

        foreach (var (student, ci, sectionId) in students.OrderBy(s => s.ClassIndex).ThenBy(s => s.Student.FullName))
        {
            db.Enrollments.Add(new Enrollment { Student = student, SessionId = ctx.ActiveSessionId, SectionId = sectionId, RollNo = NextRoll(ctx.ActiveSessionId, sectionId) });
            if (ci > 0 && student.AdmissionDate.Year < 2026)
            {
                var prevSection = ctx.Classes[ci - 1].Sections[0].Id;
                db.Enrollments.Add(new Enrollment { Student = student, SessionId = ctx.PreviousSessionId, SectionId = prevSection, RollNo = NextRoll(ctx.PreviousSessionId, prevSection) });
            }
        }

        // One student who left last month, with a leaving certificate.
        var leaver = students.First(s => s.ClassIndex >= 5).Student;
        leaver.Status = StudentStatus.Withdrawn;
        db.Withdrawals.Add(new Withdrawal
        {
            Student = leaver, WithdrawalDate = new DateOnly(2026, 11, 15), Reason = "Shifted to another city", Conduct = "Very good",
            SlcNo = $"SLC-{await sequences.NextAsync(db, SequenceKeys.Slc, ct):0000}",
            LastClass = $"{ctx.Classes[students.First(s => s.Student == leaver).ClassIndex].Name}",
        });

        await db.SaveChangesAsync(ct);
    }
}
