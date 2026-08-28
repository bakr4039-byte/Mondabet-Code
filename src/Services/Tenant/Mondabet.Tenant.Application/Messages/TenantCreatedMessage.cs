// IMPORTANT: namespace intentionally matches
// Mondabet.Identity.Infrastructure.Consumers.TenantCreatedMessage exactly (see the note
// on LeaveRequestedMessage for why — MassTransit's default RabbitMQ topology keys the
// exchange off the message type's full CLR name, and there's no shared contracts
// assembly between services here).
namespace Mondabet.Identity.Infrastructure.Consumers;

public record TenantCreatedMessage(
    Guid TenantId, string Code, string CompanyName, string AdminEmail, string AdminMobile);
