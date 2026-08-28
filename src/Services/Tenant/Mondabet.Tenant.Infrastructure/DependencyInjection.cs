using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Mondabet.Shared.Application;
using Mondabet.Tenant.Application.Interfaces;
using Mondabet.Tenant.Infrastructure.Persistence;
using Mondabet.Tenant.Infrastructure.Repositories;
using Mondabet.Shared.Infrastructure;

namespace Mondabet.Tenant.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddTenantInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<TenantDbContext>(options =>
            options.UseSqlServer(
                    configuration.GetConnectionString("TenantDb"),
                    sql => sql.MigrationsAssembly(typeof(TenantDbContext).Assembly.FullName))
                // SECURITY FIX: prevent cross-tenant schema leakage from EF model caching.
                .ReplaceService<Microsoft.EntityFrameworkCore.Infrastructure.IModelCacheKeyFactory, TenantModelCacheKeyFactory>());

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<TenantDbContext>());
        services.AddScoped<ITenantRepository, TenantRepository>();
        services.AddScoped<IPackageRepository, PackageRepository>();

        // FEATURE: publisher-only MassTransit bus so CreateTenantCommandHandler can
        // publish TenantCreatedMessage, which Identity.Api's TenantCreatedConsumer picks
        // up to provision the tenant's admin account (Keycloak user + local User row).
        services.AddMassTransit(bus =>
        {
            bus.UsingRabbitMq((ctx, cfg) =>
            {
                cfg.Host(configuration["RabbitMQ:Host"] ?? "rabbitmq", "/", h =>
                {
                    h.Username(configuration["RabbitMQ:Username"] ?? "guest");
                    h.Password(configuration["RabbitMQ:Password"] ?? "guest");
                });
            });
        });

        return services;
    }
}
