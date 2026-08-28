namespace Mondabet.Identity.Application.Interfaces;

public interface IKeycloakService
{
    Task<bool> ValidateCredentialsAsync(string identifier, string password, CancellationToken ct = default);
    Task<IReadOnlyList<string>> GetUserRolesAsync(string keycloakSubject, CancellationToken ct = default);

    /// <summary>
    /// Creates a new Keycloak user (enabled, with a temporary password the user must
    /// change on first login) and returns Keycloak's generated user id, or null on
    /// failure. The returned id is used as-is for the platform's local User.Id — see
    /// MfaVerifyCommandHandler, which looks up roles via GetUserRolesAsync(user.Id) —
    /// so callers must NOT generate their own id ahead of time.
    /// </summary>
    Task<string?> CreateUserAsync(
        string email, string mobile, string temporaryPassword, CancellationToken ct = default);

    /// <summary>Assigns a realm-level role (e.g. "CompanyAdmin") to an existing user.</summary>
    Task<bool> AssignRealmRoleAsync(string keycloakSubject, string roleName, CancellationToken ct = default);
}
