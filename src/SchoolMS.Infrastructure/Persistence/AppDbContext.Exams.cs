using Microsoft.EntityFrameworkCore;
using SchoolMS.Domain.Exams;

namespace SchoolMS.Infrastructure.Persistence;

public partial class AppDbContext
{
    public DbSet<ExamTerm> ExamTerms => Set<ExamTerm>();
    public DbSet<ExamPaper> ExamPapers => Set<ExamPaper>();
    public DbSet<Mark> Marks => Set<Mark>();
    public DbSet<GradeScale> GradeScales => Set<GradeScale>();
    public DbSet<ExamSettings> ExamSettings => Set<ExamSettings>();
    public DbSet<ResultRemark> ResultRemarks => Set<ResultRemark>();
}
