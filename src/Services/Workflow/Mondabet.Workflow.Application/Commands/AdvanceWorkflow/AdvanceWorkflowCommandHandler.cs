using MassTransit;
using MediatR;
using Mondabet.Leave.Infrastructure.Consumers;
using Mondabet.Shared.Application;
using Mondabet.Shared.Domain;
using Mondabet.Workflow.Application.Commands.StartWorkflow;
using Mondabet.Workflow.Application.DTOs;
using Mondabet.Workflow.Application.Interfaces;
using Mondabet.Workflow.Domain.Entities;

namespace Mondabet.Workflow.Application.Commands.AdvanceWorkflow;

public class AdvanceWorkflowCommandHandler
    : IRequestHandler<AdvanceWorkflowCommand, Result<WorkflowInstanceDto>>
{
    private readonly IWorkflowInstanceRepository _repo;
    private readonly IUnitOfWork _uow;
    private readonly IPublishEndpoint _publishEndpoint;

    public AdvanceWorkflowCommandHandler(
        IWorkflowInstanceRepository repo, IUnitOfWork uow, IPublishEndpoint publishEndpoint)
    {
        _repo = repo;
        _uow = uow;
        _publishEndpoint = publishEndpoint;
    }

    public async Task<Result<WorkflowInstanceDto>> Handle(
        AdvanceWorkflowCommand request, CancellationToken ct)
    {
        var instance = await _repo.GetByIdAsync(request.InstanceId, ct);
        if (instance is null) return Error.NotFound("WorkflowInstance", request.InstanceId);

        if (instance.Status != WorkflowInstanceStatus.InProgress)
            return Error.Conflict("Workflow instance is no longer in progress.");

        if (request.Dto.Approved)
            instance.Advance();
        else
            instance.Reject();

        _repo.Update(instance);
        await _uow.SaveChangesAsync(ct);

        // FEATURE: this is what actually makes a completed/rejected workflow reflect
        // back on the originating entity (e.g. a LeaveRequest) — previously nothing
        // published anything here, so WorkflowInstance could reach a terminal state
        // while the LeaveRequest.Status stayed Pending forever. Only publish on a
        // TERMINAL outcome (Completed/Rejected), not on every intermediate step advance.
        if (instance.Status is WorkflowInstanceStatus.Completed or WorkflowInstanceStatus.Rejected)
        {
            try
            {
                await _publishEndpoint.Publish(
                    new WorkflowCompletedMessage(
                        instance.EntityId,
                        instance.Status == WorkflowInstanceStatus.Completed,
                        request.Dto.Comment),
                    ct);
            }
            catch
            {
                // Best-effort: the workflow instance's own state is already saved. A
                // broker hiccup here means the originating entity won't auto-update and
                // needs manual reconciliation — worth monitoring/alerting on.
            }
        }

        return StartWorkflowCommandHandler.ToDto(instance);
    }
}
