using MediatR;
using Mondabet.Leave.Application.Commands.ApproveLeave;
using Mondabet.Leave.Application.Commands.RegisterAttachment;
using Mondabet.Leave.Application.Commands.RejectLeave;
using Mondabet.Leave.Application.Commands.RequestAttachmentUploadUrl;
using Mondabet.Leave.Application.Commands.SubmitLeave;
using Mondabet.Leave.Application.DTOs;
using Mondabet.Leave.Application.Queries.GetLeave;
using Mondabet.Leave.Application.Queries.ListAttachments;
using Mondabet.Leave.Application.Queries.ListLeaves;
using Mondabet.Leave.Domain.Entities;

namespace Mondabet.Leave.Api.Endpoints;

public static class LeaveEndpoints
{
    public static void MapLeaveEndpoints(this WebApplication app)
    {
        var leaves = app.MapGroup("/api/v1/leaves").RequireAuthorization();

        // Employee submits leave
        leaves.MapPost("/", async (
            SubmitLeaveDto dto, IMediator m,
            HttpContext ctx, CancellationToken ct) =>
        {
            var employeeId = GetEmployeeId(ctx);
            if (employeeId == Guid.Empty) return Results.Unauthorized();

            var result = await m.Send(new SubmitLeaveCommand(employeeId, dto), ct);
            return result.IsSuccess
                ? Results.Created($"/api/v1/leaves/{result.Value!.Id}", result.Value)
                : Results.BadRequest(result.Error);
        });

        // List leaves (employee sees own; admin sees all with filter)
        leaves.MapGet("/", async (
            Guid? employeeId, LeaveType? type, LeaveStatus? status,
            int page, int size, IMediator m, HttpContext ctx, CancellationToken ct) =>
        {
            // SECURITY FIX (IDOR): a non-admin caller used to be able to pass ANY
            // employeeId (or omit it to get everyone's leaves) and read other
            // employees' leave requests — including rejection reasons and other
            // personal details. Non-admins are now hard-restricted to their own
            // record regardless of what they pass in the query string.
            var isAdmin = ctx.User.IsInRole("CompanyAdmin") || ctx.User.IsInRole("SuperAdmin");
            if (!isAdmin)
            {
                var callerId = GetEmployeeId(ctx);
                if (callerId == Guid.Empty) return Results.Unauthorized();
                employeeId = callerId;
            }

            var result = await m.Send(
                new ListLeavesQuery(employeeId, type, status,
                    page == 0 ? 1 : page, size == 0 ? 20 : size),
                ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.BadRequest(result.Error);
        });

        // Get single leave
        leaves.MapGet("/{id:guid}", async (Guid id, IMediator m, HttpContext ctx, CancellationToken ct) =>
        {
            var result = await m.Send(new GetLeaveQuery(id), ct);
            if (!result.IsSuccess) return Results.NotFound(result.Error);

            // SECURITY FIX (IDOR): any authenticated employee could previously fetch
            // any OTHER employee's leave request by guessing/enumerating its GUID.
            // Only the owning employee or a CompanyAdmin/SuperAdmin may view it.
            var isAdmin = ctx.User.IsInRole("CompanyAdmin") || ctx.User.IsInRole("SuperAdmin");
            if (!isAdmin && result.Value!.EmployeeId != GetEmployeeId(ctx))
                return Results.Forbid();

            return Results.Ok(result.Value);
        });

        // Approve (CompanyAdmin)
        leaves.MapPut("/{id:guid}/approve", async (
            Guid id, ApproveLeaveDto dto, IMediator m, CancellationToken ct) =>
        {
            var result = await m.Send(new ApproveLeaveCommand(id, dto), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : MapError(result.Error!);
        }).RequireAuthorization("CompanyAdmin");

        // Reject (CompanyAdmin)
        leaves.MapPut("/{id:guid}/reject", async (
            Guid id, RejectLeaveDto dto, IMediator m, CancellationToken ct) =>
        {
            var result = await m.Send(new RejectLeaveCommand(id, dto), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : MapError(result.Error!);
        }).RequireAuthorization("CompanyAdmin");

        // FEATURE: leave request attachments (e.g. a medical certificate). Two-step
        // pre-signed-URL flow — see RequestAttachmentUploadUrlCommandHandler for why.

        // Step 1: get a short-lived direct-upload URL
        leaves.MapPost("/{id:guid}/attachments/upload-url", async (
            Guid id, RequestAttachmentUploadUrlDto dto, IMediator m, HttpContext ctx, CancellationToken ct) =>
        {
            var (callerId, isAdmin) = GetCaller(ctx);
            if (callerId == Guid.Empty) return Results.Unauthorized();

            var result = await m.Send(
                new RequestAttachmentUploadUrlCommand(id, dto, callerId, isAdmin), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : MapError(result.Error!);
        });

        // Step 2: register the file the client just uploaded to that URL
        leaves.MapPost("/{id:guid}/attachments", async (
            Guid id, RegisterAttachmentDto dto, IMediator m, HttpContext ctx, CancellationToken ct) =>
        {
            var (callerId, isAdmin) = GetCaller(ctx);
            if (callerId == Guid.Empty) return Results.Unauthorized();

            var result = await m.Send(new RegisterAttachmentCommand(id, dto, callerId, isAdmin), ct);
            return result.IsSuccess
                ? Results.Created($"/api/v1/leaves/{id}/attachments", result.Value)
                : MapError(result.Error!);
        });

        // List attachments (with fresh short-lived download URLs)
        leaves.MapGet("/{id:guid}/attachments", async (
            Guid id, IMediator m, HttpContext ctx, CancellationToken ct) =>
        {
            var (callerId, isAdmin) = GetCaller(ctx);
            if (callerId == Guid.Empty) return Results.Unauthorized();

            var result = await m.Send(new ListAttachmentsQuery(id, callerId, isAdmin), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : MapError(result.Error!);
        });
    }

    private static (Guid CallerId, bool IsAdmin) GetCaller(HttpContext ctx)
    {
        var isAdmin = ctx.User.IsInRole("CompanyAdmin") || ctx.User.IsInRole("SuperAdmin");
        return (GetEmployeeId(ctx), isAdmin);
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
            "Unauthorized" => Results.Forbid(),
            _ => Results.BadRequest(error),
        };
    }
}
