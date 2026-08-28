using MediatR;
using Mondabet.Attendance.Application.Commands.CheckIn;
using Mondabet.Attendance.Application.Commands.CheckOut;
using Mondabet.Attendance.Application.Commands.CreateShift;
using Mondabet.Attendance.Application.Commands.UpdateShift;
using Mondabet.Attendance.Application.DTOs;
using Mondabet.Attendance.Application.Queries.GetAttendanceSummary;
using Mondabet.Attendance.Application.Queries.GetCurrentShift;
using Mondabet.Attendance.Application.Queries.GetShift;
using Mondabet.Attendance.Application.Queries.ListCheckIns;
using Mondabet.Attendance.Application.Queries.ListShifts;

namespace Mondabet.Attendance.Api.Endpoints;

public static class AttendanceEndpoints
{
    public static void MapAttendanceEndpoints(this WebApplication app)
    {
        var shifts = app.MapGroup("/api/v1/shifts").RequireAuthorization("CompanyAdmin");
        var checkins = app.MapGroup("/api/v1/checkins").RequireAuthorization();

        // --- Shifts ---
        shifts.MapGet("/", async (IMediator m, CancellationToken ct) =>
        {
            var result = await m.Send(new ListShiftsQuery(), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.NotFound(result.Error);
        });

        shifts.MapPost("/", async (ShiftCreateDto dto, IMediator m, CancellationToken ct) =>
        {
            var result = await m.Send(new CreateShiftCommand(dto), ct);
            return result.IsSuccess
                ? Results.Created($"/api/v1/shifts/{result.Value!.Id}", result.Value)
                : Results.BadRequest(result.Error);
        });

        shifts.MapPut("/{id:guid}", async (Guid id, ShiftUpdateDto dto, IMediator m, CancellationToken ct) =>
        {
            var result = await m.Send(new UpdateShiftCommand(id, dto), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.NotFound(result.Error);
        });

        // Any authenticated user may look up a single shift by id (name/time window are
        // not sensitive) — needed so an employee's own attendance report can show their
        // shift's name without requiring the CompanyAdmin-only list endpoint.
        app.MapGet("/api/v1/shifts/{id:guid}", async (Guid id, IMediator m, CancellationToken ct) =>
        {
            var result = await m.Send(new GetShiftQuery(id), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.NotFound(result.Error);
        }).RequireAuthorization();

        // BUG FIX: the mobile app calls GET /shifts/current to find the shift it should
        // check in against. That route never existed — /shifts is CompanyAdmin-only, so
        // an employee had no way to even discover their shift. Registered outside the
        // "shifts" group (which requires CompanyAdmin) so any authenticated employee can
        // call it. See GetCurrentShiftQueryHandler for the current matching logic and
        // its documented limitation.
        app.MapGet("/api/v1/shifts/current", async (IMediator m, CancellationToken ct) =>
        {
            var result = await m.Send(new GetCurrentShiftQuery(), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.NotFound(result.Error);
        }).RequireAuthorization();

        // --- Check-ins ---
        checkins.MapPost("/", async (
            CheckInRequestDto dto, IMediator m,
            HttpContext ctx, CancellationToken ct) =>
        {
            var employeeId = GetEmployeeId(ctx);
            if (employeeId == Guid.Empty) return Results.Unauthorized();

            var result = await m.Send(new CheckInCommand(employeeId, dto), ct);
            return result.IsSuccess
                ? Results.Created($"/api/v1/checkins/{result.Value!.Id}", result.Value)
                : MapError(result.Error!);
        });

        checkins.MapPost("/checkout", async (
            IMediator m, HttpContext ctx, CancellationToken ct) =>
        {
            var employeeId = GetEmployeeId(ctx);
            if (employeeId == Guid.Empty) return Results.Unauthorized();

            var result = await m.Send(new CheckOutCommand(employeeId), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.NotFound(result.Error);
        });

        // BUG FIX: the mobile app calls GET /checkins/my to show the employee their own
        // attendance history. That route never existed — GET /checkins is CompanyAdmin-
        // only (it accepts an arbitrary employeeId), so an employee genuinely could not
        // view their own check-in history through the API at all.
        checkins.MapGet("/my", async (
            DateTime? from, DateTime? to,
            int page, int size, IMediator m, HttpContext ctx, CancellationToken ct) =>
        {
            var employeeId = GetEmployeeId(ctx);
            if (employeeId == Guid.Empty) return Results.Unauthorized();

            var result = await m.Send(
                new ListCheckInsQuery(employeeId, from, to, page == 0 ? 1 : page, size == 0 ? 20 : size),
                ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.BadRequest(result.Error);
        });

        checkins.MapGet("/", async (
            Guid? employeeId, DateTime? from, DateTime? to,
            int page, int size, IMediator m, CancellationToken ct) =>
        {
            var result = await m.Send(
                new ListCheckInsQuery(employeeId, from, to, page == 0 ? 1 : page, size == 0 ? 20 : size),
                ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.BadRequest(result.Error);
        }).RequireAuthorization("CompanyAdmin");

        // Attendance summary per employee
        app.MapGet("/api/v1/attendance/employee/{id:guid}", async (
            Guid id, DateTime from, DateTime to, IMediator m, HttpContext ctx, CancellationToken ct) =>
        {
            // Allow employees to pull their OWN summary (needed by the mobile
            // "my attendance" screen); anyone else's summary still requires CompanyAdmin.
            var isAdmin = ctx.User.IsInRole("CompanyAdmin") || ctx.User.IsInRole("SuperAdmin");
            if (!isAdmin && id != GetEmployeeId(ctx))
                return Results.Forbid();

            var result = await m.Send(new GetAttendanceSummaryQuery(id, from, to), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.NotFound(result.Error);
        }).RequireAuthorization();
    }

    private static Guid GetEmployeeId(HttpContext ctx)
    {
        var sub = ctx.User.FindFirst("sub")?.Value
               ?? ctx.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(sub, out var id) ? id : Guid.Empty;
    }

    private static IResult MapError(object error)
    {
        var code = error?.GetType().GetProperty("Code")?.GetValue(error)?.ToString() ?? "";
        return code switch
        {
            "NotFound" => Results.NotFound(error),
            "Conflict" => Results.Conflict(error),
            _ => Results.BadRequest(error),
        };
    }
}
