using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Mondabet.Identity.Application.Interfaces;
using Mondabet.Identity.Infrastructure.Consumers;
using Mondabet.Identity.Infrastructure.Persistence;
using Mondabet.Identity.Infrastructure.Repositories;
using Mondabet.Identity.Infrastructure.Services;
using Mondabet.Shared.Application;
using Mondabet.Shared.Infrastructure;

namespace Mondabet.Identity.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddIdentityInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<IdentityDbContext>(options =>
            options.UseSqlServer(
                    configuration.GetConnectionString("IdentityDb"),
                    sql => sql.MigrationsAssembly(typeof(IdentityDbContext).Assembly.FullName))
                // SECURITY FIX: prevent cross-tenant schema leakage from EF model caching.
                .ReplaceService<Microsoft.EntityFrameworkCore.Infrastructure.IModelCacheKeyFactory, TenantModelCacheKeyFactory>());

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<IdentityDbContext>());

        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IBiometricDeviceRepository, BiometricDeviceRepository>();

        services.AddScoped<IJwtTokenService, JwtTokenService>();
        services.AddScoped<IOtpService, OtpService>();
        services.AddScoped<IBiometricService, BiometricService>();
        services.AddScoped<INafathService, NafathService>();

        services.AddHttpClient<IKeycloakService, KeycloakService>(client =>
        {
            var baseUrl = configuration["Keycloak:BaseUrl"];
            if (!string.IsNullOrEmpty(baseUrl))
                client.BaseAddress = new Uri(baseUrl);
        });

        // Backs subscription-expiry enforcement at login — see
        // ITenantStatusService/TenantStatusService and Tenant-svc's
        // /internal/tenants/{id}/status endpoint for the full picture.
        services.AddHttpClient<ITenantStatusService, TenantStatusService>(client =>
            client.BaseAddress = new Uri(
                configuration["Services:TenantApiBaseUrl"] ?? "http://tenant-svc:8080"));

        services.AddStackExchangeRedisCache(options =>
            options.Configuration = configuration.GetConnectionString("Redis"));

        // FEATURE: consumes TenantCreatedMessage (published by Tenant.Api) to actually
        // provision the new tenant's admin login — see TenantCreatedConsumer.
        services.AddMassTransit(bus =>
        {
            bus.AddConsumer<TenantCreatedConsumer>();

            bus.UsingRabbitMq((ctx, cfg) =>
            {
                cfg.Host(configuration["RabbitMQ:Host"] ?? "rabbitmq", "/", h =>
                {
                    h.Username(configuration["RabbitMQ:Username"] ?? "guest");
                    h.Password(configuration["RabbitMQ:Password"] ?? "guest");
                });

                cfg.ReceiveEndpoint("identity-tenant-created", e =>
                {
                    e.ConfigureConsumer<TenantCreatedConsumer>(ctx);
                });
            });
        });

        return services;
    }
}
