using Microsoft.EntityFrameworkCore;
using SchoolMS.Domain.Academics;
using SchoolMS.Domain.Staffing;

namespace SchoolMS.Infrastructure.Persistence;

public partial class AppDbContext
{
    public DbSet<AcademicSession> AcademicSessions => Set<AcademicSession>();
    public DbSet<SchoolClass> Classes => Set<SchoolClass>();
    public DbSet<Section> Sections => Set<Section>();
    public DbSet<Subject> Subjects => Set<Subject>();
    public DbSet<ClassSubject> ClassSubjects => Set<ClassSubject>();
    public DbSet<TeacherAssignment> TeacherAssignments => Set<TeacherAssignment>();
    public DbSet<Staff> Staff => Set<Staff>();
}
