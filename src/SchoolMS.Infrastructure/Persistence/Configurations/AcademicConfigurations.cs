using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SchoolMS.Domain.Academics;
using SchoolMS.Domain.Staffing;

namespace SchoolMS.Infrastructure.Persistence.Configurations;

internal static class Sql
{
    /// <summary>Unique indexes ignore soft-deleted rows.</summary>
    public const string NotDeleted = "is_deleted = false";
}

internal sealed class AcademicSessionConfiguration : IEntityTypeConfiguration<AcademicSession>
{
    public void Configure(EntityTypeBuilder<AcademicSession> b)
    {
        b.ToTable("academic_sessions");
        b.Property(x => x.Name).HasMaxLength(50);
        b.HasIndex(x => new { x.SchoolId, x.Name }).IsUnique().HasFilter(Sql.NotDeleted);
        // Exactly one active session per school.
        b.HasIndex(x => x.SchoolId).IsUnique().HasFilter("is_active = true AND is_deleted = false").HasDatabaseName("ux_academic_sessions_one_active");
    }
}

internal sealed class SchoolClassConfiguration : IEntityTypeConfiguration<SchoolClass>
{
    public void Configure(EntityTypeBuilder<SchoolClass> b)
    {
        b.ToTable("classes");
        b.Property(x => x.Name).HasMaxLength(50);
        b.HasIndex(x => new { x.SchoolId, x.Name }).IsUnique().HasFilter(Sql.NotDeleted);
        b.HasMany(x => x.Sections).WithOne(x => x.Class).HasForeignKey(x => x.ClassId);
        b.HasMany(x => x.Subjects).WithOne(x => x.Class).HasForeignKey(x => x.ClassId);
    }
}

internal sealed class SectionConfiguration : IEntityTypeConfiguration<Section>
{
    public void Configure(EntityTypeBuilder<Section> b)
    {
        b.Property(x => x.Name).HasMaxLength(20);
        b.HasIndex(x => new { x.ClassId, x.Name }).IsUnique().HasFilter(Sql.NotDeleted);
    }
}

internal sealed class SubjectConfiguration : IEntityTypeConfiguration<Subject>
{
    public void Configure(EntityTypeBuilder<Subject> b)
    {
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.Code).HasMaxLength(20);
        b.HasIndex(x => new { x.SchoolId, x.Name }).IsUnique().HasFilter(Sql.NotDeleted);
    }
}

internal sealed class ClassSubjectConfiguration : IEntityTypeConfiguration<ClassSubject>
{
    public void Configure(EntityTypeBuilder<ClassSubject> b)
    {
        b.HasIndex(x => new { x.ClassId, x.SubjectId }).IsUnique().HasFilter(Sql.NotDeleted);
    }
}

internal sealed class TeacherAssignmentConfiguration : IEntityTypeConfiguration<TeacherAssignment>
{
    public void Configure(EntityTypeBuilder<TeacherAssignment> b)
    {
        b.HasIndex(x => new { x.SessionId, x.SectionId, x.SubjectId }).IsUnique().HasFilter(Sql.NotDeleted);
        b.HasIndex(x => new { x.SessionId, x.StaffId });
    }
}

internal sealed class StaffConfiguration : IEntityTypeConfiguration<Staff>
{
    public void Configure(EntityTypeBuilder<Staff> b)
    {
        b.ToTable("staff");
        b.Property(x => x.EmployeeNo).HasMaxLength(20);
        b.Property(x => x.FullName).HasMaxLength(150);
        b.Property(x => x.FatherName).HasMaxLength(150);
        b.Property(x => x.Cnic).HasMaxLength(15);
        b.Property(x => x.Mobile).HasMaxLength(20);
        b.Property(x => x.Designation).HasMaxLength(100);
        b.Property(x => x.Qualification).HasMaxLength(150);
        b.HasIndex(x => new { x.SchoolId, x.EmployeeNo }).IsUnique().HasFilter(Sql.NotDeleted);
        b.HasIndex(x => x.UserId);
    }
}
