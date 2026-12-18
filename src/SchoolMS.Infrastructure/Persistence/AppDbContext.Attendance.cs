using Microsoft.EntityFrameworkCore;
using SchoolMS.Domain.Attendance;
using SchoolMS.Domain.Messaging;

namespace SchoolMS.Infrastructure.Persistence;

public partial class AppDbContext
{
    public DbSet<StudentAttendance> StudentAttendance => Set<StudentAttendance>();
    public DbSet<Holiday> Holidays => Set<Holiday>();
    public DbSet<AttendanceSettings> AttendanceSettings => Set<AttendanceSettings>();
    public DbSet<SmsTemplate> SmsTemplates => Set<SmsTemplate>();
    public DbSet<SmsOutbox> SmsOutbox => Set<SmsOutbox>();
    public DbSet<SmsSettings> SmsSettings => Set<SmsSettings>();
}
