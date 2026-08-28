using Mondabet.Report.Application.Interfaces;

namespace Mondabet.Report.Infrastructure.Services;

/// <summary>
/// Stub — still unimplemented. Unlike attendance data (single tenant, fixed by
/// HttpAttendanceDataService), this backs the SuperAdmin company-wide report, which
/// aggregates data ACROSS ALL TENANTS (tenant count, employee count per tenant, last
/// activity). That's a materially different, cross-tenant concern — see
/// PROJECT-STATUS.md.
/// </summary>
public class StubTenantDataService : ITenantDataService
{
    public Task<IReadOnlyList<TenantSummaryRow>> GetTenantSummaryRowsAsync(
        CancellationToken ct = default)
    {
        IReadOnlyList<TenantSummaryRow> rows = Array.Empty<TenantSummaryRow>();
        return Task.FromResult(rows);
    }
}
