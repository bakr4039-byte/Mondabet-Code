using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Mondabet.Shared.Application;

namespace Mondabet.Shared.Infrastructure;

/// <summary>
/// SECURITY FIX: By default, EF Core builds and caches the compiled model ONCE per
/// DbContext CLR type (not per instance). <see cref="BaseDbContext.OnModelCreating"/>
/// assigns a different default schema per tenant ("tenant_{tenantId}") based on
/// <see cref="ITenantProvider"/>, but without this factory the default cache key ignores
/// the tenant. That means only the FIRST tenant whose request happens to build the model
/// "wins" the schema — every other tenant's queries silently run against that same
/// (wrong) schema for the lifetime of the process, causing cross-tenant data leakage.
///
/// Including the tenant id in the model cache key forces EF Core to build (and cache)
/// one model per tenant, so each tenant is always evaluated against its own schema.
///
/// Registered via <c>.ReplaceService&lt;IModelCacheKeyFactory, TenantModelCacheKeyFactory&gt;()</c>
/// on every AddDbContext call for a DbContext that derives from BaseDbContext.
/// </summary>
public class TenantModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime)
    {
        var tenantProvider = context.GetService<ITenantProvider>();
        return (context.GetType(), tenantProvider.TenantId ?? Guid.Empty, designTime);
    }
}
