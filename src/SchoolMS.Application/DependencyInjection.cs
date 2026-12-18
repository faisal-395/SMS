using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using SchoolMS.Application.Abstractions;
using SchoolMS.Application.Setup;

namespace SchoolMS.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, includeInternalTypes: true);
        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<Backup.BackupService>();
        services.AddScoped<SetupService>();
        services.AddScoped<Auditing.AuditLogService>();
        services.AddScoped<Academics.AccessScope>();
        services.AddScoped<Academics.SchoolProfileService>();
        services.AddScoped<Academics.SessionService>();
        services.AddScoped<Academics.ClassService>();
        services.AddScoped<Academics.SubjectService>();
        services.AddScoped<Academics.TeacherAssignmentService>();
        services.AddScoped<Academics.LookupService>();
        services.AddScoped<Staffing.StaffService>();
        services.AddScoped<Students.StudentService>();
        services.AddScoped<Students.WithdrawalService>();
        services.AddScoped<Students.PromotionService>();
        services.AddScoped<Students.StudentDocumentService>();
        services.AddScoped<Students.StudentImportService>();
        services.AddScoped<Students.StudentPrintService>();
        services.AddScoped<Fees.FeeSetupService>();
        services.AddScoped<Fees.VoucherService>();
        services.AddScoped<Fees.FeeCollectionService>();
        services.AddScoped<Fees.FeeReportService>();
        services.AddScoped<Fees.FeePrintService>();
        services.AddScoped<Students.IStudentBalanceProvider, Fees.FeeBalanceProvider>();
        services.AddScoped<Attendance.AttendanceService>();
        services.AddScoped<Attendance.AttendanceSetupService>();
        services.AddScoped<Attendance.AttendanceReportService>();
        services.AddScoped<Messaging.SmsService>();
        services.AddScoped<Messaging.SmsDispatcher>();
        services.AddScoped<Exams.ExamSetupService>();
        services.AddScoped<Exams.MarksService>();
        services.AddScoped<Exams.ResultService>();
        services.AddScoped<Payroll.StaffAttendanceService>();
        services.AddScoped<Payroll.PayrollSetupService>();
        services.AddScoped<Payroll.PayrollService>();
        services.AddScoped<Dashboard.DashboardService>();
        services.AddScoped<Dashboard.SearchService>();
        services.AddScoped<Students.IPromotionResultProvider, Exams.ResultPromotionProvider>();
        return services;
    }
}
