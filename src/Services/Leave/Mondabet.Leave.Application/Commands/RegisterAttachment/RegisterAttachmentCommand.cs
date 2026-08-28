using MediatR;
using Mondabet.Leave.Application.DTOs;
using Mondabet.Shared.Domain;

namespace Mondabet.Leave.Application.Commands.RegisterAttachment;

public record RegisterAttachmentCommand(
    Guid LeaveRequestId, RegisterAttachmentDto Dto, Guid CallerEmployeeId, bool CallerIsAdmin)
    : IRequest<Result<LeaveAttachmentDto>>;
