using SchoolMS.Application.Academics;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Fees;
using SchoolMS.Application.Staffing;
using SchoolMS.Application.Students;
using SchoolMS.Infrastructure.Excel;
using SchoolMS.Infrastructure.Services;

namespace SchoolMS.Tests.TestSupport;

/// <summary>Builds Application services over a test database.</summary>
public static class Services
{
    public static SessionService Sessions(TestFactory f) => new(f, f.User, new SessionValidator());
    public static ClassService Classes(TestFactory f) => new(f, f.User, new ClassValidator(), new SectionValidator());
    public static SubjectService Subjects(TestFactory f) => new(f, f.User, new SubjectValidator());
    public static TeacherAssignmentService Assignments(TestFactory f) => new(f, f.User, new TeacherAssignmentValidator());
    public static StaffService Staff(TestFactory f) => new(f, f.User, null!, f.CurrentSchool, new StaffValidator());
    public static AccessScope Scope(TestFactory f) => new(f.User, f);

    public static StoragePaths Paths { get; } = new(Path.Combine(Path.GetTempPath(), "schoolms-tests"));

    public static StudentService Students(TestFactory f) =>
        new(f, f.User, new SequenceGenerator(f.CurrentSchool), f.License, Scope(f), Paths,
            new AdmissionValidator(), new StudentEditValidator(), new GuardianValidator());

    public static WithdrawalService Withdrawals(TestFactory f, decimal dues = 0) =>
        new(f, f.User, new SequenceGenerator(f.CurrentSchool), new FixedBalance(dues), new WithdrawalValidator());

    public static PromotionService Promotion(TestFactory f, IReadOnlyDictionary<Guid, bool>? results = null) =>
        new(f, f.User, new FixedResults(results ?? new Dictionary<Guid, bool>()));

    public static StudentImportService Import(TestFactory f) => new(f, f.User, new ExcelService(), Students(f), new LookupService(f));

    public static FeeSetupService FeeSetup(TestFactory f) => new(f, f.User, new FeeHeadValidator(), new FeeSettingsValidator(), new ConcessionValidator());
    public static VoucherService Vouchers(TestFactory f) => new(f, f.User, new SequenceGenerator(f.CurrentSchool), f.Clock, new ChargeValidator());
    public static FeeCollectionService Collection(TestFactory f) => new(f, f.User, new SequenceGenerator(f.CurrentSchool), f.Clock, new PaymentValidator());
    public static FeeReportService FeeReports(TestFactory f) => new(f, f.User, new ExcelService(), f.Clock);
    public static FeeBalanceProvider Balance(TestFactory f) => new(f);

    private sealed class FixedBalance(decimal dues) : IStudentBalanceProvider
    {
        public Task<decimal> GetOutstandingAsync(Guid studentId, CancellationToken ct = default) => Task.FromResult(dues);
    }

    private sealed class FixedResults(IReadOnlyDictionary<Guid, bool> map) : IPromotionResultProvider
    {
        public Task<IReadOnlyDictionary<Guid, bool>> GetResultsAsync(Guid sessionId, Guid sectionId, CancellationToken ct = default) => Task.FromResult(map);
    }
}
