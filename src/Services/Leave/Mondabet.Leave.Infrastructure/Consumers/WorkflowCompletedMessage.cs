// IMPORTANT: namespace intentionally matches
// Mondabet.Workflow.Application.Messages.WorkflowCompletedMessage in the Workflow
// service (a different assembly, no shared contracts project) — see the note on
// LeaveRequestedMessage for why this must match exactly for MassTransit's default
// RabbitMQ topology to route correctly.
namespace Mondabet.Leave.Infrastructure.Consumers;

/// <summary>
/// Published by Workflow-svc when a leave's approval workflow reaches a final outcome —
/// either because the multi-step workflow instance completed/was rejected, or because no
/// workflow definition applied at all (auto-approved). EntityId is the LeaveRequestId.
/// </summary>
public record WorkflowCompletedMessage(Guid EntityId, bool Approved, string? Comment);
