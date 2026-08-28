using MassTransit;
using MediatR;
using Mondabet.Leave.Application.DTOs;
using Mondabet.Leave.Application.Interfaces;
using Mondabet.Leave.Domain.Entities;
using Mondabet.Shared.Application;
using Mondabet.Shared.Domain;
using Mondabet.Workflow.Infrastructure.Consumers;

namespace Mondabet.Leave.Application.Commands.SubmitLeave;

public class SubmitLeaveCommandHandler : IRequestHandler<SubmitLeaveCommand, Result<LeaveDto>>
{
    private readonly ILeaveRepository _repo;
    private readonly IUnitOfWork _uow;
    private readonly ITenantProvider _tenantProvider;
    private readonly IPublishEndpoint _publishEndpoint;

    public SubmitLeaveCommandHandler(
        ILeaveRepository repo, IUnitOfWork uow,
        ITenantProvider tenantProvider, IPublishEndpoint publishEndpoint)
    {
        _repo = repo;
        _uow = uow;
        _tenantProvider = tenantProvider;
        _publishEndpoint = publishEndpoint;
    }

    public async Task<Result<LeaveDto>> Handle(SubmitLeaveCommand request, CancellationToken ct)
    {
        var d = request.Dto;
        var leave = LeaveRequest.Create(
            request.EmployeeId, d.LeaveType, d.StartDate, d.Reason,
            d.EndDate, d.StartTime, d.EndTime);

        await _repo.AddAsync(leave, ct);
        await _uow.SaveChangesAsync(ct);

        // BUG FIX: this event was never actually published — Workflow service already
        // has a working LeaveRequestedConsumer waiting for it (see
        // Mondabet.Workflow.Infrastructure.Consumers.LeaveRequestedConsumer), but nothing
        // on this side ever called Publish, so the approval workflow silently never
        // started for ANY leave request. Publish failures here should not fail the leave
        // submission itself — the request is already saved; a transient broker outage
        // shouldn't block the employee, though it does mean the workflow won't auto-start
        // (worth monitoring/alerting on in production, e.g. via an outbox pattern).
        try
        {
            await _publishEndpoint.Publish(
                new LeaveRequestedMessage(
                    leave.Id,
                    _tenantProvider.TenantId ?? Guid.Empty,
                    (int)leave.LeaveType),
                ct);
        }
        catch
        {
            // Swallow: see comment above. A dedicated outbox/retry mechanism is a
            // reasonable follow-up if this needs stronger delivery guarantees.
        }

        return ToDto(leave);
    }

    internal static LeaveDto ToDto(LeaveRequest l) => new(
        l.Id, l.EmployeeId, l.LeaveType,
        l.StartDate, l.EndDate, l.StartTime, l.EndTime,
        l.Reason, l.Status, l.RejectionReason, l.ApprovalComment,
        l.CreatedAt);
}
