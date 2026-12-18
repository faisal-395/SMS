using Microsoft.EntityFrameworkCore;
using SchoolMS.Domain.Common;
using SchoolMS.Domain.Students;

namespace SchoolMS.Infrastructure.Persistence;

public partial class AppDbContext
{
    public DbSet<Family> Families => Set<Family>();
    public DbSet<Guardian> Guardians => Set<Guardian>();
    public DbSet<Student> Students => Set<Student>();
    public DbSet<Enrollment> Enrollments => Set<Enrollment>();
    public DbSet<StudentDocument> StudentDocuments => Set<StudentDocument>();
    public DbSet<Withdrawal> Withdrawals => Set<Withdrawal>();
    public DbSet<NumberSequence> NumberSequences => Set<NumberSequence>();
}
