using MediatR;
using Mondabet.Leave.Application.Interfaces;
using Mondabet.Shared.Domain;
using Mondabet.Shared.Infrastructure.Storage;

namespace Mondabet.Leave.Application.Queries.ListAttachments;

public class ListAttachmentsQueryHandler
    : IRequestHandler<ListAttachmentsQuery, Result<IReadOnlyList<AttachmentWithUrlDto>>>
{
    private const string Bucket = "leave-attachments";
    private const int DownloadExpirySeconds = 3600;

    private readonly ILeaveRepository _repo;
    private readonly IStorageService _storage;

    public ListAttachmentsQueryHandler(ILeaveRepository repo, IStorageService storage)
    {
        _repo = repo;
        _storage = storage;
    }

    public async Task<Result<IReadOnlyList<AttachmentWithUrlDto>>> Handle(
        ListAttachmentsQuery request, CancellationToken ct)
    {
        var leave = await _repo.GetByIdAsync(request.LeaveRequestId, ct);
        if (leave is null) return Error.NotFound("LeaveRequest", request.LeaveRequestId);

        if (!request.CallerIsAdmin && leave.EmployeeId != request.CallerEmployeeId)
            return Error.Unauthorized("You may only view attachments on your own leave request.");

        var attachments = await _repo.GetAttachmentsAsync(request.LeaveRequestId, ct);

        var result = new List<AttachmentWithUrlDto>(attachments.Count);
        foreach (var a in attachments)
        {
            var url = await _storage.GetPresignedDownloadUrlAsync(Bucket, a.FileUrl, DownloadExpirySeconds, ct);
            result.Add(new AttachmentWithUrlDto(a.Id, a.FileName, url, a.CreatedAt));
        }

        return result;
    }
}
