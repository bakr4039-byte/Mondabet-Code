// See the note in Mondabet.Tenant.Application/Messages/TenantCreatedMessage.cs — this is
// the Identity-side compiled copy of the exact same contract (same namespace, same
// shape). Keep both in sync if the contract ever changes.
namespace Mondabet.Identity.Infrastructure.Consumers;

public record TenantCreatedMessage(
    Guid TenantId, string Code, string CompanyName, string AdminEmail, string AdminMobile);
