using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Mondabet.Report.Application.Interfaces;
using Mondabet.Report.Infrastructure.Services;

namespace Mondabet.Report.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddReportInfrastructure(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IReportGenerator, ReportGenerator>();

        services.AddHttpContextAccessor();

        // Base URLs default to the same in-cluster service names the Gateway's own
        // YARP config already routes to (see Mondabet.Gateway/appsettings.json) —
        // configurable via "Services:AttendanceApiBaseUrl" / "Services:EmployeeApiBaseUrl"
        // for environments that name things differently.
        services.AddHttpClient("attendance-svc", client =>
            client.BaseAddress = new Uri(
                configuration["Services:AttendanceApiBaseUrl"] ?? "http://attendance-svc:8080"));

        services.AddHttpClient("employee-svc", client =>
            client.BaseAddress = new Uri(
                configuration["Services:EmployeeApiBaseUrl"] ?? "http://employee-svc:8080"));

        services.AddScoped<IAttendanceDataService, HttpAttendanceDataService>();

        // NOTE: ITenantDataService (used by the company-wide/SuperAdmin report) is a
        // separate, cross-tenant aggregation concern — still backed by
        // StubTenantDataService. Not addressed here; see PROJECT-STATUS.md.
        services.AddScoped<ITenantDataService, StubTenantDataService>();

        return services;
    }
}
