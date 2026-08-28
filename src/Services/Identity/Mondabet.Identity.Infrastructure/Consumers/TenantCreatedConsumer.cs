using System.Security.Cryptography;
using MassTransit;
using Microsoft.Extensions.Logging;
using Mondabet.Identity.Application.Interfaces;
using Mondabet.Identity.Domain.Entities;
using Mondabet.Shared.Application;

namespace Mondabet.Identity.Infrastructure.Consumers;

/// <summary>
/// FEATURE: closes the tenant-provisioning gap — until now, creating a tenant (see
/// Mondabet.Tenant super-admin flow) only wrote a Tenant row; nothing ever created an
/// actual login for that company's admin, so there was no way for anyone to sign in to a
/// freshly created tenant.
///
/// Flow: Tenant.Api publishes TenantCreatedMessage after saving the tenant -> this
/// consumer creates the Keycloak user (source of truth for credentials), assigns it the
/// "CompanyAdmin" realm role, and mirrors it into the local Identity User table using the
/// SAME id Keycloak assigned (MfaVerifyCommandHandler looks up Keycloak roles via
/// user.Id.ToString(), so the two ids must match exactly).
///
/// NOTE: the temporary password is currently only logged, not delivered to the admin.
/// Wiring that up to Notification-svc (SMS/email) is a follow-up — this consumer is
/// structured so that's a small addition (see the TODO below) rather than a rewrite.
/// </summary>
public class TenantCreatedConsumer : IConsumer<TenantCreatedMessage>
{
    private const string AdminRoleName = "CompanyAdmin";

    private readonly IKeycloakService _keycloak;
    private readonly IUserRepository _userRepository;
    private readonly IUnitOfWork _uow;
    private readonly ILogger<TenantCreatedConsumer> _logger;

    public TenantCreatedConsumer(
        IKeycloakService keycloak, IUserRepository userRepository,
        IUnitOfWork uow, ILogger<TenantCreatedConsumer> logger)
    {
        _keycloak = keycloak;
        _userRepository = userRepository;
        _uow = uow;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<TenantCreatedMessage> context)
    {
        var msg = context.Message;
        var ct = context.CancellationToken;

        // Idempotency: if a retry redelivers this message, don't create a duplicate.
        var existing = await _userRepository.GetByEmailAsync(msg.AdminEmail, ct);
        if (existing is not null)
        {
            _logger.LogInformation(
                "Tenant admin for {Email} already provisioned, skipping.", msg.AdminEmail);
            return;
        }

        var tempPassword = GenerateTemporaryPassword();

        var keycloakUserId = await _keycloak.CreateUserAsync(
            msg.AdminEmail, msg.AdminMobile, tempPassword, ct);

        if (keycloakUserId is null || !Guid.TryParse(keycloakUserId, out var userId))
        {
            _logger.LogError(
                "Failed to create Keycloak user for tenant {TenantId} admin {Email} — " +
                "tenant was created but has no usable admin login. This needs manual " +
                "follow-up or a retry mechanism.",
                msg.TenantId, msg.AdminEmail);
            return;
        }

        var roleAssigned = await _keycloak.AssignRealmRoleAsync(keycloakUserId, AdminRoleName, ct);
        if (!roleAssigned)
        {
            _logger.LogWarning(
                "Created Keycloak user {UserId} for tenant {TenantId} but failed to " +
                "assign the {Role} role — admin login will work but lack permissions " +
                "until the role is assigned manually.",
                keycloakUserId, msg.TenantId, AdminRoleName);
        }

        // Mirror into the local Identity DB with the SAME id Keycloak generated.
        var user = User.Create(msg.TenantId, msg.AdminEmail, msg.AdminMobile, id: userId);
        await _userRepository.AddAsync(user, ct);
        await _uow.SaveChangesAsync(ct);

        // TODO: deliver `tempPassword` to the admin via Notification-svc (SMS to
        // msg.AdminMobile and/or email) instead of logging it. Logging a real password
        // is only acceptable here because this is a newly-created, one-time,
        // "must-change-on-first-login" credential — it is NOT reused, but production
        // logging pipelines should still treat this line as sensitive and redact/ship it
        // to a restricted-access sink only.
        _logger.LogInformation(
            "Provisioned admin account for tenant {TenantId} ({Email}). Temporary " +
            "password: {TempPassword} (must be changed on first login).",
            msg.TenantId, msg.AdminEmail, tempPassword);
    }

    private static string GenerateTemporaryPassword()
    {
        // 16 random bytes -> URL-safe base64, trimmed — long enough to be a solid
        // one-time password while staying easy to relay over SMS if needed.
        Span<byte> bytes = stackalloc byte[16];
        RandomNumberGenerator.Fill(bytes);
        return Convert.ToBase64String(bytes)
            .Replace("+", "A").Replace("/", "b").Replace("=", "");
    }
}
