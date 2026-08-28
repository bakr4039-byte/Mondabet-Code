using MediatR;
using Mondabet.Leave.Application.DTOs;
using Mondabet.Leave.Application.Interfaces;
using Mondabet.Shared.Domain;
using Mondabet.Shared.Infrastructure.Storage;

namespace Mondabet.Leave.Application.Commands.RequestAttachmentUploadUrl;

/// <summary>
/// FEATURE: LeaveAttachment previously existed only as a domain entity + EF mapping —
/// there was no way for a client to actually attach a file to a leave request. This
/// implements the standard "pre-signed URL" upload pattern: the client asks the API for
/// a short-lived direct-upload URL, PUTs the file straight to object storage (bypassing
/// the API for the file bytes themselves), then calls RegisterAttachmentCommand to record
/// the resulting object key against the leave request.
/// </summary>
public class RequestAttachmentUploadUrlCommandHandler
    : IRequestHandler<RequestAttachmentUploadUrlCommand, Result<AttachmentUploadUrlDto>>
{
    private const string Bucket = "leave-attachments";
    private const int ExpirySeconds = 300;

    private readonly ILeaveRepository _repo;
    private readonly IStorageService _storage;

    public RequestAttachmentUploadUrlCommandHandler(ILeaveRepository repo, IStorageService storage)
    {
        _repo = repo;
        _storage = storage;
    }

    public async Task<Result<AttachmentUploadUrlDto>> Handle(
        RequestAttachmentUploadUrlCommand request, CancellationToken ct)
    {
        var leave = await _repo.GetByIdAsync(request.LeaveRequestId, ct);
        if (leave is null) return Error.NotFound("LeaveRequest", request.LeaveRequestId);

        if (!request.CallerIsAdmin && leave.EmployeeId != request.CallerEmployeeId)
            return Error.Unauthorized("You may only attach files to your own leave request.");

        var safeFileName = Path.GetFileName(request.Dto.FileName);
        if (string.IsNullOrWhiteSpace(safeFileName))
            return Error.Validation("A valid file name is required.");

        var objectKey = $"{request.LeaveRequestId}/{Guid.NewGuid()}-{safeFileName}";
        var url = await _storage.GetPresignedUploadUrlAsync(Bucket, objectKey, ExpirySeconds, ct);

        return new AttachmentUploadUrlDto(url, objectKey, ExpirySeconds);
    }
}
