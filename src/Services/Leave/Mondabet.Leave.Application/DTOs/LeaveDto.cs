using Mondabet.Leave.Domain.Entities;

namespace Mondabet.Leave.Application.DTOs;

public record LeaveDto(
    Guid Id,
    Guid EmployeeId,
    LeaveType LeaveType,
    DateOnly StartDate,
    DateOnly? EndDate,
    TimeOnly? StartTime,
    TimeOnly? EndTime,
    string Reason,
    LeaveStatus Status,
    string? RejectionReason,
    string? ApprovalComment,
    DateTime CreatedAt);

public record SubmitLeaveDto(
    LeaveType LeaveType,
    DateOnly StartDate,
    string Reason,
    DateOnly? EndDate = null,
    TimeOnly? StartTime = null,
    TimeOnly? EndTime = null);

public record ApproveLeaveDto(string? Comment);

public record RejectLeaveDto(string Reason);

/// <summary>Request to generate a pre-signed URL the client uploads the file to directly.</summary>
public record RequestAttachmentUploadUrlDto(string FileName);

public record AttachmentUploadUrlDto(string UploadUrl, string ObjectKey, int ExpirySeconds);

/// <summary>Registers a file the client already uploaded to the pre-signed URL above.</summary>
public record RegisterAttachmentDto(string ObjectKey, string FileName);

public record LeaveAttachmentDto(Guid Id, Guid LeaveRequestId, string FileName, DateTime CreatedAt);
