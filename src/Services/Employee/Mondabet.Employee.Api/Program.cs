using FluentValidation;
using MediatR;
using Mondabet.Employee.Api.Endpoints;
using Mondabet.Employee.Infrastructure;
using Mondabet.Shared.Application.Behaviors;
using Mondabet.Shared.Infrastructure;
using Mondabet.Shared.Infrastructure.Security;
using Mondabet.Employee.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEmployeeInfrastructure(builder.Configuration);

builder.Services.AddMediatR(cfg =>
    cfg.RegisterServicesFromAssembly(
        typeof(Mondabet.Employee.Application.Commands.CreateEmployee.CreateEmployeeCommand).Assembly));

builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
builder.Services.AddValidatorsFromAssembly(
    typeof(Mondabet.Employee.Application.Commands.CreateEmployee.CreateEmployeeCommand).Assembly);

builder.Services.AddScoped<TenantProvider>();
builder.Services.AddScoped<Mondabet.Shared.Application.ITenantProvider>(
    sp => sp.GetRequiredService<TenantProvider>());

builder.Services.AddMondabetJwtAuthentication(builder.Configuration, builder.Environment);

builder.Services.AddAuthorization(options =>
{
    // SECURITY FIX: this service had no "CompanyAdmin" policy registered at all, even
    // though employee mutation endpoints reference it — meaning create/update/delete/
    // import were reachable by ANY authenticated user (any employee), not just admins.
    options.AddPolicy("CompanyAdmin", policy =>
        policy.RequireRole("CompanyAdmin", "SuperAdmin"));
});
builder.Services.AddHealthChecks()
    .AddSqlServer(builder.Configuration.GetConnectionString("EmployeeDb")!);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// NOTE: order matters — TenantMiddleware reads the "tid" claim from context.User,
// which is only populated AFTER UseAuthentication() has run.
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<TenantMiddleware>();

app.MapEmployeeEndpoints();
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
    var db = scope.ServiceProvider.GetRequiredService<EmployeeDbContext>();
    await db.Database.EnsureCreatedAsync();
}

app.Run();
