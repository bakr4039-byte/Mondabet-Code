using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Mondabet.Leave.Application.Interfaces;
using Mondabet.Leave.Infrastructure.Consumers;
using Mondabet.Leave.Infrastructure.Persistence;
using Mondabet.Leave.Infrastructure.Repositories;
using Mondabet.Shared.Application;
using Mondabet.Shared.Infrastructure;
using Mondabet.Shared.Infrastructure.Storage;

namespace Mondabet.Leave.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddLeaveInfrastructure(
        this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<LeaveDbContext>(options =>
            options.UseSqlServer(configuration.GetConnectionString("DefaultConnection"))
                // SECURITY FIX: prevent cross-tenant schema leakage from EF model caching.
                .ReplaceService<Microsoft.EntityFrameworkCore.Infrastructure.IModelCacheKeyFactory, TenantModelCacheKeyFactory>());

        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<LeaveDbContext>());
        services.AddScoped<ILeaveRepository, LeaveRepository>();

        // Backs the leave-attachment upload feature (pre-signed MinIO URLs).
        services.Configure<MinioOptions>(configuration.GetSection("Minio"));
        services.AddSingleton<IStorageService, MinioStorageService>();

        // Publishes LeaveRequestedMessage (SubmitLeaveCommandHandler) and consumes
        // WorkflowCompletedMessage (WorkflowCompletedConsumer) — see that consumer's
        // doc comment for why this closes the loop with Workflow-svc.
        services.AddMassTransit(bus =>
        {
            bus.AddConsumer<WorkflowCompletedConsumer>();

            bus.UsingRabbitMq((ctx, cfg) =>
            {
                cfg.Host(configuration["RabbitMQ:Host"] ?? "rabbitmq", "/", h =>
                {
                    h.Username(configuration["RabbitMQ:Username"] ?? "guest");
                    h.Password(configuration["RabbitMQ:Password"] ?? "guest");
                });

                cfg.ReceiveEndpoint("leave-workflow-completed", e =>
                {
                    e.ConfigureConsumer<WorkflowCompletedConsumer>(ctx);
                });
            });
        });

        return services;
    }
}
