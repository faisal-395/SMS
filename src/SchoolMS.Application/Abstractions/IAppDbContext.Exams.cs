using Microsoft.EntityFrameworkCore;
using SchoolMS.Domain.Exams;

namespace SchoolMS.Application.Abstractions;

public partial interface IAppDbContext
{
    DbSet<ExamTerm> ExamTerms { get; }
    DbSet<ExamPaper> ExamPapers { get; }
    DbSet<Mark> Marks { get; }
    DbSet<GradeScale> GradeScales { get; }
    DbSet<ExamSettings> ExamSettings { get; }
    DbSet<ResultRemark> ResultRemarks { get; }
}
