using SchoolMS.Application.Academics;
using SchoolMS.Application.Staffing;

namespace SchoolMS.Tests.TestSupport;

/// <summary>Builds Application services over a test database.</summary>
public static class Services
{
    public static SessionService Sessions(TestFactory f) => new(f, f.User, new SessionValidator());
    public static ClassService Classes(TestFactory f) => new(f, f.User, new ClassValidator(), new SectionValidator());
    public static SubjectService Subjects(TestFactory f) => new(f, f.User, new SubjectValidator());
    public static TeacherAssignmentService Assignments(TestFactory f) => new(f, f.User, new TeacherAssignmentValidator());
    public static StaffService Staff(TestFactory f) => new(f, f.User, null!, f.CurrentSchool, new StaffValidator());
    public static AccessScope Scope(TestFactory f) => new(f.User, f);
}
