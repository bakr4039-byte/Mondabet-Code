using MediatR;
using Mondabet.Leave.Application.DTOs;
using Mondabet.Leave.Application.Interfaces;
using Mondabet.Shared.Application;
using Mondabet.Shared.Domain;
using LeaveAttachmentEntity = Mondabet.Leave.Domain.Entities.LeaveAttachment;

namespace Mondabet.Leave.Application.Commands.RegisterAttachment;

public class RegisterAttachmentCommandHandler
    : IRequestHandler<RegisterAttachmentCommand, Result<LeaveAttachmentDto>>
{
    private readonly ILeaveRepository _repo;
    private readonly IUnitOfWork _uow;

    public RegisterAttachmentCommandHandler(ILeaveRepository repo, IUnitOfWork uow)
    {
        _repo = repo;
        _uow = uow;
    }

    public async Task<Result<LeaveAttachmentDto>> Handle(
        RegisterAttachmentCommand request, CancellationToken ct)
    {
        var leave = await _repo.GetByIdAsync(request.LeaveRequestId, ct);
        if (leave is null) return Error.NotFound("LeaveRequest", request.LeaveRequestId);

        if (!request.CallerIsAdmin && leave.EmployeeId != request.CallerEmployeeId)
            return Error.Unauthorized("You may only attach files to your own leave request.");

        // Defense in depth: the object key must be the one WE issued for this leave
        // request (see RequestAttachmentUploadUrlCommandHandler), not an arbitrary
        // client-supplied path into shared storage.
        if (!request.Dto.ObjectKey.StartsWith($"{request.LeaveRequestId}/", StringComparison.Ordinal))
            return Error.Validation("Invalid object key for this leave request.");

        var attachment = LeaveAttachmentEntity.Create(
            request.LeaveRequestId, request.Dto.ObjectKey, request.Dto.FileName);

        await _repo.AddAttachmentAsync(attachment, ct);
        await _uow.SaveChangesAsync(ct);

        return new LeaveAttachmentDto(
            attachment.Id, attachment.LeaveRequestId, attachment.FileName, attachment.CreatedAt);
    }
}
