using MediatR;
using Mondabet.Clarification.Application.Commands.CreateClarification;
using Mondabet.Clarification.Application.Commands.RespondClarification;
using Mondabet.Clarification.Application.DTOs;
using Mondabet.Clarification.Application.Queries.ListClarifications;

namespace Mondabet.Clarification.Api.Endpoints;

public static class ClarificationEndpoints
{
    public static void MapClarificationEndpoints(this WebApplication app)
    {
        var clarifications = app.MapGroup("/api/v1/clarifications")
            .RequireAuthorization();

        // BUSINESS RULE FIX: this was backwards. A Clarification is a QUESTION a
        // manager asks a specific employee (e.g. "explain your absence on Jan 5") and
        // the EMPLOYEE answers it (see Clarification.Question / .ResponseText and the
        // mobile ClarificationResponseScreen, which shows the question to the employee
        // and lets THEM type the response). The endpoint used to allow ANY authenticated
        // user to create a clarification about themselves, and required CompanyAdmin to
        // respond — meaning a manager could never ask anything, and an employee could
        // never answer. Create now requires CompanyAdmin (targeting whichever employee
        // is named in the body); Respond now requires the owning employee (or an admin).

        // Manager: create a clarification request targeting a specific employee
        clarifications.MapPost("/", async (
            CreateClarificationDto dto, IMediator m, CancellationToken ct) =>
        {
            var result = await m.Send(new CreateClarificationCommand(dto), ct);
            return result.IsSuccess
                ? Results.Created($"/api/v1/clarifications/{result.Value!.Id}", result.Value)
                : Results.BadRequest(result.Error);
        }).RequireAuthorization("CompanyAdmin");

        // Employee: list clarifications addressed to them (or admin, any employee)
        clarifications.MapGet("/employee/{employeeId:guid}", async (
            Guid employeeId, IMediator m, HttpContext ctx, CancellationToken ct) =>
        {
            // SECURITY FIX (IDOR): a non-admin caller could previously pass ANY
            // employeeId in the route and read another employee's clarification
            // history and manager questions. Only the target employee or a
            // CompanyAdmin/SuperAdmin may view it.
            var isAdmin = ctx.User.IsInRole("CompanyAdmin") || ctx.User.IsInRole("SuperAdmin");
            if (!isAdmin && employeeId != GetEmployeeId(ctx))
                return Results.Forbid();

            var result = await m.Send(new ListClarificationsQuery(employeeId), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.BadRequest(result.Error);
        });

        // Employee: respond to a clarification addressed to them
        clarifications.MapPut("/{id:guid}/respond", async (
            Guid id, RespondClarificationDto dto, IMediator m, HttpContext ctx, CancellationToken ct) =>
        {
            var isAdmin = ctx.User.IsInRole("CompanyAdmin") || ctx.User.IsInRole("SuperAdmin");
            var callerId = GetEmployeeId(ctx);
            if (callerId == Guid.Empty) return Results.Unauthorized();

            var result = await m.Send(
                new RespondClarificationCommand(id, dto, callerId, isAdmin), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : MapError(result.Error!);
        }).RequireAuthorization();
    }

    private static IResult MapError(object error)
    {
        var code = error?.GetType().GetProperty("Code")?.GetValue(error)?.ToString() ?? "";
        return code switch
        {
            "NotFound" => Results.NotFound(error),
            "Conflict" => Results.Conflict(error),
            "Unauthorized" => Results.Forbid(),
            _ => Results.BadRequest(error),
        };
    }

    private static Guid GetEmployeeId(HttpContext ctx)
    {
        var sub = ctx.User.FindFirst("sub")?.Value
               ?? ctx.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(sub, out var id) ? id : Guid.Empty;
    }
}
