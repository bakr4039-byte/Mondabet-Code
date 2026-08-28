using MediatR;
using Mondabet.Attendance.Application.Commands.CreateShift;
using Mondabet.Attendance.Application.DTOs;
using Mondabet.Attendance.Application.Interfaces;
using Mondabet.Shared.Domain;

namespace Mondabet.Attendance.Application.Queries.GetCurrentShift;

/// <summary>
/// BUG FIX: the mobile app calls GET /shifts/current to know which shift the employee
/// should check in against, but no such endpoint (or query) existed at all — /shifts is
/// CompanyAdmin-only, so a regular employee had no way to discover their shift.
///
/// LIMITATION: the Attendance domain has no employee→shift assignment of its own (that
/// link — Employee.ShiftId — lives in the Employee service, a separate database/service
/// boundary). Until that's exposed to Attendance (e.g. via an event or a lookup call),
/// this returns the first shift whose time window currently contains "now", which is a
/// reasonable approximation for a single-shift-per-day setup but is NOT a substitute for
/// a real per-employee shift assignment once multiple concurrent shifts exist.
/// </summary>
public class GetCurrentShiftQueryHandler : IRequestHandler<GetCurrentShiftQuery, Result<ShiftDto?>>
{
    private readonly IShiftRepository _repo;

    public GetCurrentShiftQueryHandler(IShiftRepository repo) => _repo = repo;

    public async Task<Result<ShiftDto?>> Handle(GetCurrentShiftQuery request, CancellationToken ct)
    {
        var shifts = await _repo.GetAllAsync(ct);
        var now = TimeOnly.FromDateTime(DateTime.UtcNow);

        var current = shifts.FirstOrDefault(s => IsWithinWindow(now, s.StartTime, s.EndTime));

        return current is null ? (ShiftDto?)null : CreateShiftCommandHandler.ToDto(current);
    }

    private static bool IsWithinWindow(TimeOnly now, TimeOnly start, TimeOnly end)
        => start <= end
            ? now >= start && now <= end
            : now >= start || now <= end;
}
