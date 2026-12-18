using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SchoolMS.Domain.Common;
using SchoolMS.Domain.Students;

namespace SchoolMS.Infrastructure.Persistence.Configurations;

internal sealed class FamilyConfiguration : IEntityTypeConfiguration<Family>
{
    public void Configure(EntityTypeBuilder<Family> b)
    {
        b.ToTable("families");
        b.Property(x => x.Code).HasMaxLength(20);
        b.HasIndex(x => new { x.SchoolId, x.Code }).IsUnique().HasFilter(Sql.NotDeleted);
        b.HasMany(x => x.Guardians).WithOne(x => x.Family).HasForeignKey(x => x.FamilyId);
        b.HasMany(x => x.Students).WithOne(x => x.Family).HasForeignKey(x => x.FamilyId);
    }
}

internal sealed class GuardianConfiguration : IEntityTypeConfiguration<Guardian>
{
    public void Configure(EntityTypeBuilder<Guardian> b)
    {
        b.Property(x => x.Name).HasMaxLength(150);
        b.Property(x => x.Relation).HasMaxLength(30);
        b.Property(x => x.Cnic).HasMaxLength(15);
        b.Property(x => x.Mobile).HasMaxLength(20);
        b.Property(x => x.WhatsApp).HasMaxLength(20);
        b.Property(x => x.Occupation).HasMaxLength(100);
        b.HasIndex(x => x.Cnic);
        b.HasIndex(x => x.Mobile);
    }
}

internal sealed class StudentConfiguration : IEntityTypeConfiguration<Student>
{
    public void Configure(EntityTypeBuilder<Student> b)
    {
        b.Property(x => x.AdmissionNo).HasMaxLength(30);
        b.Property(x => x.FullName).HasMaxLength(150);
        b.Property(x => x.FatherName).HasMaxLength(150);
        b.Property(x => x.BFormNo).HasMaxLength(15);
        b.Property(x => x.Religion).HasMaxLength(30);
        b.Property(x => x.BloodGroup).HasMaxLength(5);
        b.Property(x => x.PreviousSchool).HasMaxLength(200);
        b.HasIndex(x => new { x.SchoolId, x.AdmissionNo }).IsUnique().HasFilter(Sql.NotDeleted);
        b.HasIndex(x => x.FullName);
        b.HasIndex(x => x.Status);
        b.HasOne(x => x.Guardian).WithMany().HasForeignKey(x => x.GuardianId);
    }
}

internal sealed class EnrollmentConfiguration : IEntityTypeConfiguration<Enrollment>
{
    public void Configure(EntityTypeBuilder<Enrollment> b)
    {
        b.Property(x => x.RollNo).HasMaxLength(10);
        b.HasOne(x => x.Student).WithMany(x => x.Enrollments).HasForeignKey(x => x.StudentId);
        b.HasIndex(x => new { x.StudentId, x.SessionId }).IsUnique().HasFilter(Sql.NotDeleted);
        b.HasIndex(x => new { x.SessionId, x.SectionId });
    }
}

internal sealed class StudentDocumentConfiguration : IEntityTypeConfiguration<StudentDocument>
{
    public void Configure(EntityTypeBuilder<StudentDocument> b)
    {
        b.Property(x => x.Title).HasMaxLength(150);
        b.Property(x => x.FileName).HasMaxLength(255);
        b.Property(x => x.ContentType).HasMaxLength(100);
        b.HasIndex(x => x.StudentId);
    }
}

internal sealed class WithdrawalConfiguration : IEntityTypeConfiguration<Withdrawal>
{
    public void Configure(EntityTypeBuilder<Withdrawal> b)
    {
        b.Property(x => x.SlcNo).HasMaxLength(20);
        b.Property(x => x.Conduct).HasMaxLength(50);
        b.Property(x => x.LastClass).HasMaxLength(80);
        b.Property(x => x.Remarks).Unbounded();
        b.HasIndex(x => x.StudentId);
        b.HasIndex(x => new { x.SchoolId, x.SlcNo }).IsUnique().HasFilter(Sql.NotDeleted);
    }
}

internal sealed class NumberSequenceConfiguration : IEntityTypeConfiguration<NumberSequence>
{
    public void Configure(EntityTypeBuilder<NumberSequence> b)
    {
        b.HasKey(x => new { x.SchoolId, x.Key });
        b.Property(x => x.Key).HasMaxLength(50);
    }
}
