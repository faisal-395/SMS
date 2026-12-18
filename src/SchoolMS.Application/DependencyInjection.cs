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
        return services;
    }
}
