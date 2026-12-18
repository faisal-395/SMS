using SchoolMS.Application.Attendance;

namespace SchoolMS.Application.Printing;

public sealed record AttendanceRegisterData(SchoolHeader School, AttendanceRegister Register);

public partial interface IPdfRenderer
{
    byte[] AttendanceRegister(AttendanceRegisterData data);
}
