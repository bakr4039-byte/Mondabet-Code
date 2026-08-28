using MediatR;
using Mondabet.Leave.Application.DTOs;
using Mondabet.Shared.Domain;

namespace Mondabet.Leave.Application.Commands.RequestAttachmentUploadUrl;

public record RequestAttachmentUploadUrlCommand(
    Guid LeaveRequestId, RequestAttachmentUploadUrlDto Dto, Guid CallerEmployeeId, bool CallerIsAdmin)
    : IRequest<Result<AttachmentUploadUrlDto>>;
