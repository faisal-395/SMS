using Microsoft.EntityFrameworkCore;
using SchoolMS.Domain.Attendance;
using SchoolMS.Domain.Messaging;

namespace SchoolMS.Application.Abstractions;

public partial interface IAppDbContext
{
    DbSet<StudentAttendance> StudentAttendance { get; }
    DbSet<Holiday> Holidays { get; }
    DbSet<AttendanceSettings> AttendanceSettings { get; }
    DbSet<SmsTemplate> SmsTemplates { get; }
    DbSet<SmsOutbox> SmsOutbox { get; }
    DbSet<SmsSettings> SmsSettings { get; }
}
