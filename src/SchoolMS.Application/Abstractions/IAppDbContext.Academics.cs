using Microsoft.EntityFrameworkCore;
using SchoolMS.Domain.Academics;
using SchoolMS.Domain.Staffing;

namespace SchoolMS.Application.Abstractions;

public partial interface IAppDbContext
{
    DbSet<AcademicSession> AcademicSessions { get; }
    DbSet<SchoolClass> Classes { get; }
    DbSet<Section> Sections { get; }
    DbSet<Subject> Subjects { get; }
    DbSet<ClassSubject> ClassSubjects { get; }
    DbSet<TeacherAssignment> TeacherAssignments { get; }
    DbSet<Staff> Staff { get; }
}
