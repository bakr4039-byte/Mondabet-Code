using MediatR;
using Mondabet.Attendance.Application.DTOs;
using Mondabet.Attendance.Application.Interfaces;
using Mondabet.Attendance.Domain.Entities;
using Mondabet.Attendance.Domain.Services;
using Mondabet.Shared.Application;
using Mondabet.Shared.Domain;

namespace Mondabet.Attendance.Application.Commands.CheckIn;

public class CheckInCommandHandler : IRequestHandler<CheckInCommand, Result<CheckInDto>>
{
    private readonly IAttendanceRepository _attendanceRepo;
    private readonly IShiftRepository _shiftRepo;
    private readonly IUnitOfWork _uow;

    public CheckInCommandHandler(
        IAttendanceRepository attendanceRepo,
        IShiftRepository shiftRepo,
        IUnitOfWork uow)
    {
        _attendanceRepo = attendanceRepo;
        _shiftRepo = shiftRepo;
        _uow = uow;
    }

    public async Task<Result<CheckInDto>> Handle(CheckInCommand request, CancellationToken ct)
    {
        var d = request.Dto;

        var shift = await _shiftRepo.GetByIdAsync(d.ShiftId, ct);
        if (shift is null) return Error.NotFound("Shift", d.ShiftId);

        if (await _attendanceRepo.HasCheckInTodayAsync(request.EmployeeId, d.ShiftId, ct))
            return Error.Conflict("Already checked in for this shift today.");

        var isWithin = GeofenceService.IsWithinGeofence(
            d.Latitude, d.Longitude,
            shift.Latitude, shift.Longitude,
            shift.RadiusMeters);

        // BUG FIX: CLAUDE.md §8 ("GPS Attendance Rule") specifies check-in is allowed
        // ONLY when the employee is within the shift's geofence AND the current time
        // falls within the shift's start/end window. Neither condition was previously
        // enforced — isWithinGeofence was computed and merely stored on the record,
        // and the shift time window was never checked at all, so any employee could
        // check in from anywhere at any time and it would still succeed.
        if (!isWithin)
            return Error.Validation("Check-in rejected: you are outside the shift's allowed location radius.");

        var nowLocal = TimeOnly.FromDateTime(DateTime.UtcNow);
        if (!IsWithinShiftWindow(nowLocal, shift.StartTime, shift.EndTime))
            return Error.Validation("Check-in rejected: outside the shift's scheduled time window.");

        var record = AttendanceRecord.Create(
            request.EmployeeId, d.ShiftId,
            d.Latitude, d.Longitude,
            isWithin, d.DeviceId);

        await _attendanceRepo.AddAsync(record, ct);
        await _uow.SaveChangesAsync(ct);

        return ToDto(record);
    }

    /// <summary>
    /// Handles shifts that cross midnight (e.g. StartTime 22:00, EndTime 06:00) as well
    /// as same-day shifts (e.g. 09:00–17:00).
    /// </summary>
    private static bool IsWithinShiftWindow(TimeOnly now, TimeOnly start, TimeOnly end)
        => start <= end
            ? now >= start && now <= end
            : now >= start || now <= end;

    internal static CheckInDto ToDto(AttendanceRecord r) => new(
        r.Id, r.EmployeeId, r.ShiftId, r.CheckInTime, r.CheckOutTime,
        r.CheckInLat, r.CheckInLng, r.IsWithinGeofence, r.DeviceId);
}
