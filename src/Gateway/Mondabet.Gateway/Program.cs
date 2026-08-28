using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Mondabet.Shared.Infrastructure;
using Mondabet.Shared.Infrastructure.Security;

var builder = WebApplication.CreateBuilder(args);

// YARP Reverse Proxy
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

// Tenant resolution (scoped)
builder.Services.AddScoped<TenantProvider>();
builder.Services.AddScoped<Mondabet.Shared.Application.ITenantProvider>(
    sp => sp.GetRequiredService<TenantProvider>());

// JWT validation — must trust the SAME issuer/key pair Identity.Api signs tokens with,
// not Keycloak's JWKS (Keycloak is only the credential store here). See
// Mondabet.Shared.Infrastructure.Security.JwtAuthenticationExtensions for details.
builder.Services.AddMondabetJwtAuthentication(builder.Configuration, builder.Environment);

builder.Services.AddAuthorization();

// Rate limiting
builder.Services.AddRateLimiter(options =>
{
    // /auth/** – 10 req/min per IP
    options.AddFixedWindowLimiter("auth-policy", cfg =>
    {
        cfg.Window = TimeSpan.FromMinutes(1);
        cfg.PermitLimit = 10;
        cfg.QueueLimit = 0;
        cfg.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
    });

    // /api/** – 200 req/min per JWT sub
    options.AddFixedWindowLimiter("api-policy", cfg =>
    {
        cfg.Window = TimeSpan.FromMinutes(1);
        cfg.PermitLimit = 200;
        cfg.QueueLimit = 5;
        cfg.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
    });

    // /reports/** – 5 req/min per JWT sub
    options.AddFixedWindowLimiter("reports-policy", cfg =>
    {
        cfg.Window = TimeSpan.FromMinutes(1);
        cfg.PermitLimit = 5;
        cfg.QueueLimit = 0;
        cfg.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
    });

    options.RejectionStatusCode = 429;
});

// CORS
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        var allowedOrigins = builder.Configuration
            .GetSection("AllowedOrigins")
            .Get<string[]>() ?? [];

        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

builder.Services.AddHealthChecks();

var app = builder.Build();

app.UseRateLimiter();
app.UseCors();
// NOTE: order matters — TenantMiddleware reads the "tid" claim from context.User,
// which is only populated AFTER UseAuthentication() has run.
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<TenantMiddleware>();

app.MapReverseProxy();
app.MapHealthChecks("/health/live");
app.MapHealthChecks("/health/ready");

app.Run();
