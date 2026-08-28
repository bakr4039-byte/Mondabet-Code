using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Mondabet.Report.Application.Interfaces;

namespace Mondabet.Report.Infrastructure.Services;

/// <summary>
/// FEATURE: replaces StubAttendanceDataService (which always returned an empty list).
/// Report-svc has no attendance or employee data of its own — it calls Attendance-svc
/// and Employee-svc directly over HTTP, forwarding the CALLER'S OWN bearer token, so
/// authorization is enforced identically to a normal request from that same user (a
/// CompanyAdmin can pull any employee's data / the whole tenant; a regular employee can
/// only pull their own — see the role check below, which picks the same-permission
/// endpoint on the Attendance side accordingly).
///
/// Base URLs come from the "Services:AttendanceApiBaseUrl" / "Services:EmployeeApiBaseUrl"
/// config keys, defaulting to the in-cluster service names already used by the Gateway's
/// own YARP routing (see Mondabet.Gateway/appsettings.json ReverseProxy:Clusters) — NOT a
/// guess, this mirrors the one existing authoritative source of those names in this repo.
/// These calls go DIRECTLY to the service (not back through the Gateway) to avoid an
/// unnecessary extra hop; that's why they use the plain internal :8080 addresses rather
/// than a public-facing URL.
/// </summary>
public class HttpAttendanceDataService : IAttendanceDataService
{
    private readonly HttpClient _attendanceClient;
    private readonly HttpClient _employeeClient;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<HttpAttendanceDataService> _logger;

    public HttpAttendanceDataService(
        IHttpClientFactory httpClientFactory,
        IHttpContextAccessor httpContextAccessor,
        ILogger<HttpAttendanceDataService> logger)
    {
        _attendanceClient = httpClientFactory.CreateClient("attendance-svc");
        _employeeClient = httpClientFactory.CreateClient("employee-svc");
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    public async Task<IReadOnlyList<AttendanceRow>> GetAttendanceRowsAsync(
        Guid? employeeId, DateTime from, DateTime to, CancellationToken ct = default)
    {
        var callerContext = _httpContextAccessor.HttpContext;
        var bearer = callerContext?.Request.Headers.Authorization.ToString();
        if (string.IsNullOrEmpty(bearer))
        {
            _logger.LogWarning("No inbound Authorization header to forward for attendance report.");
            return Array.Empty<AttendanceRow>();
        }

        var isAdmin = callerContext!.User.IsInRole("CompanyAdmin") || callerContext.User.IsInRole("SuperAdmin");

        // Mirrors ReportEndpoints.cs's own auth check: a non-admin caller can only ever
        // reach this with employeeId == their own id, so the self-service endpoint
        // (which doesn't accept an arbitrary employeeId at all) is always correct there.
        var checkIns = isAdmin
            ? await FetchAsync<PagedCheckIns>(
                _attendanceClient, bearer,
                $"/api/v1/checkins?{BuildQuery(employeeId, from, to)}", ct)
            : await FetchAsync<PagedCheckIns>(
                _attendanceClient, bearer,
                $"/api/v1/checkins/my?{BuildQuery(null, from, to)}", ct);

        if (checkIns is null || checkIns.Items.Count == 0)
            return Array.Empty<AttendanceRow>();

        // Batch-resolve employee names/Iqama and shift names — small N per report, so
        // sequential per-distinct-id lookups are fine; not worth a bulk endpoint yet.
        var employees = new Dictionary<Guid, EmployeeInfo>();
        var shifts = new Dictionary<Guid, string>();

        var rows = new List<AttendanceRow>(checkIns.Items.Count);
        foreach (var c in checkIns.Items)
        {
            if (!employees.TryGetValue(c.EmployeeId, out var emp))
            {
                emp = await FetchAsync<EmployeeInfo>(
                    _employeeClient, bearer, $"/api/v1/employees/{c.EmployeeId}", ct)
                    ?? new EmployeeInfo("Unknown", "-");
                employees[c.EmployeeId] = emp;
            }

            if (!shifts.TryGetValue(c.ShiftId, out var shiftName))
            {
                var shift = await FetchAsync<ShiftInfo>(
                    _attendanceClient, bearer, $"/api/v1/shifts/{c.ShiftId}", ct);
                shiftName = shift?.Name ?? "-";
                shifts[c.ShiftId] = shiftName;
            }

            rows.Add(new AttendanceRow(
                emp.FullNameEn, emp.Iqama,
                c.CheckInTime, c.CheckOutTime, c.IsWithinGeofence, shiftName));
        }

        return rows;
    }

    private static string BuildQuery(Guid? employeeId, DateTime from, DateTime to)
    {
        var q = $"from={from:O}&to={to:O}&page=1&size=500";
        return employeeId.HasValue ? $"employeeId={employeeId}&{q}" : q;
    }

    private async Task<T?> FetchAsync<T>(HttpClient client, string bearer, string path, CancellationToken ct)
        where T : class
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Authorization = AuthenticationHeaderValue.Parse(bearer);

            var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "{Service} call to {Path} returned {Status}",
                    client.BaseAddress, path, response.StatusCode);
                return null;
            }

            return await response.Content.ReadFromJsonAsync<T>(cancellationToken: ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed calling {Path} on {BaseAddress}", path, client.BaseAddress);
            return null;
        }
    }

    // Minimal shapes matching the upstream services' actual DTOs (see
    // Mondabet.Attendance.Application.DTOs.CheckInDto / ShiftDto and
    // Mondabet.Employee.Application.DTOs.EmployeeDto) — only the fields this report
    // needs are declared; System.Text.Json ignores the rest.
    private record PagedCheckIns(IReadOnlyList<CheckInInfo> Items);
    private record CheckInInfo(
        Guid EmployeeId, Guid ShiftId, DateTime CheckInTime, DateTime? CheckOutTime, bool IsWithinGeofence);
    private record ShiftInfo(string Name);
    private record EmployeeInfo(string FullNameEn, string Iqama);
}
