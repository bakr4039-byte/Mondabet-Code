using System.Security.Cryptography;
using System.Text;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Mondabet.Shared.Api;
using Mondabet.Tenant.Application.Commands.CreatePackage;
using Mondabet.Tenant.Application.Commands.CreateTenant;
using Mondabet.Tenant.Application.Commands.UpdateSubscription;
using Mondabet.Tenant.Application.Commands.UpdateTenant;
using Mondabet.Tenant.Application.DTOs;
using Mondabet.Tenant.Application.Queries.GetTenant;
using Mondabet.Tenant.Application.Queries.ListPackages;
using Mondabet.Tenant.Application.Queries.ListTenants;

namespace Mondabet.Tenant.Api.Endpoints;

public static class TenantEndpoints
{
    public static void MapTenantEndpoints(this IEndpointRouteBuilder app)
    {
        var tenants = app.MapGroup("/api/v1/tenants")
            .WithTags("Tenants")
            .RequireAuthorization("SuperAdmin");

        tenants.MapGet("/", async (
            [FromQuery] int page,
            [FromQuery] int size,
            [FromQuery] string? search,
            IMediator mediator, HttpContext ctx, CancellationToken ct) =>
        {
            var result = await mediator.Send(
                new ListTenantsQuery(page < 1 ? 1 : page, size < 1 ? 20 : size, search), ct);
            return result.ToApiResult(ctx);
        });

        tenants.MapGet("/{id:guid}", async (
            Guid id, IMediator mediator, HttpContext ctx, CancellationToken ct) =>
        {
            var result = await mediator.Send(new GetTenantQuery(id), ct);
            return result.ToApiResult(ctx);
        });

        tenants.MapPost("/", async (
            [FromBody] TenantCreateDto dto,
            IMediator mediator, HttpContext ctx, CancellationToken ct) =>
        {
            var result = await mediator.Send(new CreateTenantCommand(dto), ct);
            return result.ToApiResult(ctx);
        });

        tenants.MapPut("/{id:guid}", async (
            Guid id,
            [FromBody] TenantUpdateDto dto,
            IMediator mediator, HttpContext ctx, CancellationToken ct) =>
        {
            var result = await mediator.Send(new UpdateTenantCommand(id, dto), ct);
            return result.ToApiResult(ctx);
        });

        tenants.MapPut("/{id:guid}/subscription", async (
            Guid id,
            [FromBody] SubscriptionUpdateDto dto,
            IMediator mediator, HttpContext ctx, CancellationToken ct) =>
        {
            var result = await mediator.Send(new UpdateSubscriptionCommand(id, dto), ct);
            return result.ToApiResult(ctx);
        });

        // FEATURE: closes the "no service ever checks subscription expiry" gap (see
        // PROJECT-STATUS.md) — called by Identity-svc during login, NOT by any end-user
        // client (deliberately mapped OUTSIDE the "tenants" group above, so it does NOT
        // require the SuperAdmin JWT policy — Identity-svc has no such token). There is
        // no established service-to-service auth mechanism anywhere in this codebase
        // yet (no mTLS, no shared identity provider trust), so this uses the simplest
        // defensible option: a static shared secret in a header, configured via
        // "Internal:ApiKey" (same pattern already used for e.g. RabbitMQ/Redis
        // credentials via .env). Returns ONLY the two fields needed for the check —
        // nothing else about the tenant — to limit exposure if the key is ever
        // mishandled. MUST be reachable over the internal cluster network only — never
        // route this path through the public Gateway/Ingress.
        app.MapGet("/internal/tenants/{id:guid}/status", async (
            Guid id, IMediator mediator, IConfiguration config, HttpContext ctx, CancellationToken ct) =>
        {
            var expectedKey = config["Internal:ApiKey"];
            var providedKey = ctx.Request.Headers["X-Internal-Key"].FirstOrDefault() ?? string.Empty;

            if (string.IsNullOrEmpty(expectedKey) ||
                !CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(providedKey), Encoding.UTF8.GetBytes(expectedKey)))
            {
                return Results.Unauthorized();
            }

            var result = await mediator.Send(new GetTenantQuery(id), ct);
            if (!result.IsSuccess) return Results.NotFound();

            var t = result.Value!;
            return Results.Ok(new { t.IsActive, t.SubscriptionEndDate });
        });

        // Packages
        var packages = app.MapGroup("/api/v1/packages")
            .WithTags("Packages")
            .RequireAuthorization("SuperAdmin");

        packages.MapGet("/", async (
            IMediator mediator, HttpContext ctx, CancellationToken ct) =>
        {
            var result = await mediator.Send(new ListPackagesQuery(), ct);
            return result.ToApiResult(ctx);
        });

        packages.MapPost("/", async (
            [FromBody] PackageCreateDto dto,
            IMediator mediator, HttpContext ctx, CancellationToken ct) =>
        {
            var result = await mediator.Send(new CreatePackageCommand(dto), ct);
            return result.ToApiResult(ctx);
        });
    }
}
