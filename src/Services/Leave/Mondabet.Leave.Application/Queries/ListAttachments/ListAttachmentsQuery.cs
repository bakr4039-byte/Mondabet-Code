using MediatR;
using Mondabet.Shared.Domain;

namespace Mondabet.Leave.Application.Queries.ListAttachments;

public record AttachmentWithUrlDto(Guid Id, string FileName, string DownloadUrl, DateTime CreatedAt);

public record ListAttachmentsQuery(Guid LeaveRequestId, Guid CallerEmployeeId, bool CallerIsAdmin)
    : IRequest<Result<IReadOnlyList<AttachmentWithUrlDto>>>;
