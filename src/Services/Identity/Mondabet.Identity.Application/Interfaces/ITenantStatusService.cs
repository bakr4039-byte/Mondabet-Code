namespace Mondabet.Identity.Application.Interfaces;

public record TenantStatus(bool IsActive, DateTime SubscriptionEndDate)
{
    public bool IsUsable => IsActive && SubscriptionEndDate > DateTime.UtcNow;
}

/// <summary>
/// FEATURE: backs the subscription-expiry enforcement check at login. See
/// PROJECT-STATUS.md and the /internal/tenants/{id}/status endpoint on Tenant-svc for
/// why this exists and its security model.
/// </summary>
public interface ITenantStatusService
{
    /// <summary>
    /// Returns null if the tenant lookup itself fails (network error, tenant not found,
    /// bad internal key, etc.) — callers should decide the fail-open/fail-closed
    /// behavior explicitly rather than this service silently picking one.
    /// </summary>
    Task<TenantStatus?> GetStatusAsync(Guid tenantId, CancellationToken ct = default);
}
