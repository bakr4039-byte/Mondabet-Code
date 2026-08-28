using Microsoft.AspNetCore.Http;

namespace Mondabet.Shared.Infrastructure;

/// <summary>
/// Resolves the current tenant strictly from the "tid" claim of the AUTHENTICATED,
/// signature-validated JWT.
///
/// SECURITY FIX: this middleware previously also accepted an "X-Tenant-Id" HTTP header
/// as a fallback. Because that header is fully controlled by the caller, any client
/// could set it to an arbitrary GUID and — combined with the schema-per-tenant model
/// caching bug fixed in TenantModelCacheKeyFactory — read or write another tenant's
/// data. The header is no longer trusted for tenant resolution under any circumstance.
///
/// IMPORTANT: this middleware MUST be registered AFTER app.UseAuthentication() (and
/// ideally after app.UseAuthorization()) in every service's request pipeline, otherwise
/// context.User will not yet be populated and TenantId will always resolve to null.
/// </summary>
public class TenantMiddleware
{
    private readonly RequestDelegate _next;

    public TenantMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context, TenantProvider tenantProvider)
    {
        var tenantClaim = context.User.FindFirst("tid")?.Value;

        if (Guid.TryParse(tenantClaim, out var tenantId))
        {
            tenantProvider.SetTenant(tenantId, null);
        }

        await _next(context);
    }
}
