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
        return services;
    }
}
