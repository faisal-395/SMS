using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SchoolMS.Domain.Attendance;
using SchoolMS.Domain.Messaging;

namespace SchoolMS.Infrastructure.Persistence.Configurations;

internal sealed class StudentAttendanceConfiguration : IEntityTypeConfiguration<StudentAttendance>
{
    public void Configure(EntityTypeBuilder<StudentAttendance> b)
    {
        b.ToTable("student_attendance");
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Remarks).HasMaxLength(200);
        // One record per student per date.
        b.HasIndex(x => new { x.StudentId, x.Date }).IsUnique().HasFilter(Sql.NotDeleted);
        b.HasIndex(x => new { x.SectionId, x.Date });
        b.HasIndex(x => x.Date);
    }
}

internal sealed class HolidayConfiguration : IEntityTypeConfiguration<Holiday>
{
    public void Configure(EntityTypeBuilder<Holiday> b)
    {
        b.Property(x => x.Title).HasMaxLength(100);
        b.HasIndex(x => x.FromDate);
    }
}

internal sealed class AttendanceSettingsConfiguration : IEntityTypeConfiguration<AttendanceSettings>
{
    public void Configure(EntityTypeBuilder<AttendanceSettings> b)
    {
        b.ToTable("attendance_settings");
        b.Property(x => x.WeeklyOffDays).HasMaxLength(20);
        b.Ignore(x => x.WeeklyOff);
        b.HasIndex(x => x.SchoolId).IsUnique().HasFilter(Sql.NotDeleted);
    }
}

internal sealed class SmsTemplateConfiguration : IEntityTypeConfiguration<SmsTemplate>
{
    public void Configure(EntityTypeBuilder<SmsTemplate> b)
    {
        b.Property(x => x.Name).HasMaxLength(80);
        b.Property(x => x.Purpose).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Body).HasMaxLength(1000);
        b.HasIndex(x => new { x.SchoolId, x.Name }).IsUnique().HasFilter(Sql.NotDeleted);
    }
}

internal sealed class SmsOutboxConfiguration : IEntityTypeConfiguration<SmsOutbox>
{
    public void Configure(EntityTypeBuilder<SmsOutbox> b)
    {
        b.ToTable("sms_outbox");
        b.Property(x => x.To).HasMaxLength(20);
        b.Property(x => x.Body).HasMaxLength(1000);
        b.Property(x => x.Purpose).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.DedupeKey).HasMaxLength(120);
        b.Property(x => x.LastError).HasMaxLength(500);
        b.Property(x => x.ProviderReference).HasMaxLength(100);
        b.HasIndex(x => new { x.Status, x.NextAttemptAt });
        b.HasIndex(x => new { x.SchoolId, x.DedupeKey }).IsUnique().HasFilter($"{Sql.NotDeleted} AND dedupe_key IS NOT NULL");
        b.HasIndex(x => x.CreatedAt);
    }
}

internal sealed class SmsSettingsConfiguration : IEntityTypeConfiguration<SmsSettings>
{
    public void Configure(EntityTypeBuilder<SmsSettings> b)
    {
        b.ToTable("sms_settings");
        b.Property(x => x.Provider).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.UrlTemplate).HasMaxLength(1000);
        b.Property(x => x.PostBodyTemplate).HasMaxLength(2000);
        b.Property(x => x.SenderId).HasMaxLength(30);
        b.Property(x => x.SuccessMarker).HasMaxLength(100);
        b.HasIndex(x => x.SchoolId).IsUnique().HasFilter(Sql.NotDeleted);
    }
}
