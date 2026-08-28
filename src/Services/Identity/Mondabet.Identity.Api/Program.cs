using FluentValidation;
using MediatR;
using Mondabet.Identity.Api.Endpoints;
using Mondabet.Identity.Infrastructure;
using Mondabet.Shared.Application.Behaviors;
using Mondabet.Shared.Infrastructure;
using Mondabet.Shared.Infrastructure.Security;
using Mondabet.Identity.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// Infrastructure (DB, Redis, Services)
builder.Services.AddIdentityInfrastructure(builder.Configuration);

// MediatR
builder.Services.AddMediatR(cfg =>
    cfg.RegisterServicesFromAssembly(
        typeof(Mondabet.Identity.Application.Commands.Login.LoginCommand).Assembly));

// FluentValidation pipeline
builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
builder.Services.AddValidatorsFromAssembly(
    typeof(Mondabet.Identity.Application.Commands.Login.LoginCommandValidator).Assembly);

// Tenant resolution
builder.Services.AddScoped<TenantProvider>();
builder.Services.AddScoped<Mondabet.Shared.Application.ITenantProvider>(
    sp => sp.GetRequiredService<TenantProvider>());

// JWT authentication (RS256 – validated against the SAME key pair Identity.Api uses to
// sign tokens; see Mondabet.Shared.Infrastructure.Security.JwtAuthenticationExtensions).
builder.Services.AddMondabetJwtAuthentication(builder.Configuration, builder.Environment);

builder.Services.AddAuthorization();

// Health checks
builder.Services.AddHealthChecks()
    .AddSqlServer(builder.Configuration.GetConnectionString("IdentityDb")!)
    .AddRedis(builder.Configuration.GetConnectionString("Redis")!);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// NOTE: order matters — TenantMiddleware reads the "tid" claim from context.User,
// which is only populated AFTER UseAuthentication() has run.
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<TenantMiddleware>();

app.MapAuthEndpoints();

app.MapHealthChecks("/health/live");
app.MapHealthChecks("/health/ready");

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Auto-migrate on startup
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
    await db.Database.EnsureCreatedAsync();
}

app.Run();
