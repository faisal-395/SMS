using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SchoolMS.Domain.Exams;

namespace SchoolMS.Infrastructure.Persistence.Configurations;

internal sealed class ExamTermConfiguration : IEntityTypeConfiguration<ExamTerm>
{
    public void Configure(EntityTypeBuilder<ExamTerm> b)
    {
        b.Property(x => x.Name).HasMaxLength(60);
        b.Property(x => x.Weightage).HasColumnType("numeric(5,2)");
        b.Property(x => x.PublishedBy).HasMaxLength(100);
        b.HasIndex(x => new { x.SessionId, x.Name }).IsUnique().HasFilter(Sql.NotDeleted);
        b.HasMany(x => x.Papers).WithOne(x => x.Term).HasForeignKey(x => x.TermId);
    }
}

internal sealed class ExamPaperConfiguration : IEntityTypeConfiguration<ExamPaper>
{
    public void Configure(EntityTypeBuilder<ExamPaper> b)
    {
        b.Property(x => x.TotalMarks).HasColumnType("numeric(6,2)");
        b.Property(x => x.PassingMarks).HasColumnType("numeric(6,2)");
        b.HasIndex(x => new { x.TermId, x.ClassId, x.SubjectId }).IsUnique().HasFilter(Sql.NotDeleted);
    }
}

internal sealed class MarkConfiguration : IEntityTypeConfiguration<Mark>
{
    public void Configure(EntityTypeBuilder<Mark> b)
    {
        b.Property(x => x.Obtained).HasColumnType("numeric(6,2)");
        b.HasIndex(x => new { x.PaperId, x.StudentId }).IsUnique().HasFilter(Sql.NotDeleted);
        b.HasIndex(x => x.StudentId);
    }
}

internal sealed class GradeScaleConfiguration : IEntityTypeConfiguration<GradeScale>
{
    public void Configure(EntityTypeBuilder<GradeScale> b)
    {
        b.ToTable("grade_scale");
        b.Property(x => x.Grade).HasMaxLength(5);
        b.Property(x => x.MinPercent).HasColumnType("numeric(5,2)");
        b.Property(x => x.Remarks).HasMaxLength(60);
    }
}

internal sealed class ExamSettingsConfiguration : IEntityTypeConfiguration<ExamSettings>
{
    public void Configure(EntityTypeBuilder<ExamSettings> b)
    {
        b.ToTable("exam_settings");
        b.Property(x => x.PassPercent).HasColumnType("numeric(5,2)");
        b.HasIndex(x => x.SchoolId).IsUnique().HasFilter(Sql.NotDeleted);
    }
}

internal sealed class ResultRemarkConfiguration : IEntityTypeConfiguration<ResultRemark>
{
    public void Configure(EntityTypeBuilder<ResultRemark> b)
    {
        b.Property(x => x.Remarks).HasMaxLength(300);
        b.HasIndex(x => new { x.TermId, x.StudentId }).IsUnique().HasFilter(Sql.NotDeleted);
    }
}
