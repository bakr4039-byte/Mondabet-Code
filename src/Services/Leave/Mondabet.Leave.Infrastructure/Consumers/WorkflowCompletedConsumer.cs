using MassTransit;
using MediatR;
using Microsoft.Extensions.Logging;
using Mondabet.Leave.Application.Commands.ApproveLeave;
using Mondabet.Leave.Application.Commands.RejectLeave;
using Mondabet.Leave.Application.DTOs;

namespace Mondabet.Leave.Infrastructure.Consumers;

/// <summary>
/// FEATURE: closes the "workflow decides, but nothing tells Leave about it" gap. Before
/// this, a leave's approval workflow (started by LeaveRequestedConsumer in Workflow-svc)
/// could complete or get rejected, or have no workflow apply at all, and the originating
/// LeaveRequest.Status would just stay Pending forever — the two systems never talked to
/// each other in this direction.
///
/// Reuses the existing ApproveLeaveCommand/RejectLeaveCommand handlers (rather than
/// mutating the entity directly) so the same "already decided" Conflict guard applies
/// here too — if a CompanyAdmin already approved/rejected manually via the direct
/// endpoint before the workflow message arrives, this is a no-op, not a double-decision.
/// The direct /leaves/{id}/approve|reject endpoints remain available as a manual
/// override/fast-path; this consumer is what makes the workflow-driven path actually
/// take effect too.
/// </summary>
public class WorkflowCompletedConsumer : IConsumer<WorkflowCompletedMessage>
{
    private readonly IMediator _mediator;
    private readonly ILogger<WorkflowCompletedConsumer> _logger;

    public WorkflowCompletedConsumer(IMediator mediator, ILogger<WorkflowCompletedConsumer> logger)
    {
        _mediator = mediator;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<WorkflowCompletedMessage> context)
    {
        var msg = context.Message;
        var ct = context.CancellationToken;

        var result = msg.Approved
            ? await _mediator.Send(
                new ApproveLeaveCommand(msg.EntityId, new ApproveLeaveDto(msg.Comment)), ct)
            : await _mediator.Send(
                new RejectLeaveCommand(msg.EntityId, new RejectLeaveDto(msg.Comment ?? "Rejected by workflow.")), ct);

        if (!result.IsSuccess)
        {
            // Expected/benign case: leave was already decided manually (Conflict) or the
            // id doesn't exist (NotFound, e.g. stale message). Anything else is worth a
            // closer look.
            var log = result.Error!.Code == "Conflict" ? LogLevel.Information : LogLevel.Warning;
            _logger.Log(log,
                "Workflow outcome for leave {LeaveId} not applied: {Code} — {Message}",
                msg.EntityId, result.Error.Code, result.Error.Message);
        }
    }
}
