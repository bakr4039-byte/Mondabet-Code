// IMPORTANT: this namespace is intentionally identical to
// Mondabet.Workflow.Infrastructure.Consumers.LeaveRequestedMessage (a different service,
// different assembly, no shared project reference). MassTransit's default RabbitMQ
// topology names the exchange after the message type's full CLR name (namespace + type
// name) — with no shared contracts assembly between services, publisher and consumer
// must agree on that string exactly, or the message is published to an exchange nothing
// is bound to and silently disappears. Keep this file's namespace AND record shape in
// sync with the consumer's definition if either ever changes.
namespace Mondabet.Workflow.Infrastructure.Consumers;

public record LeaveRequestedMessage(Guid LeaveRequestId, Guid TenantId, int LeaveType);
