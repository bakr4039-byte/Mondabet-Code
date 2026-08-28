using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Mondabet.Identity.Application.Interfaces;

namespace Mondabet.Identity.Infrastructure.Services;

public class KeycloakService : IKeycloakService
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _config;
    private readonly ILogger<KeycloakService> _logger;

    public KeycloakService(HttpClient httpClient, IConfiguration config, ILogger<KeycloakService> logger)
    {
        _httpClient = httpClient;
        _config = config;
        _logger = logger;
    }

    public async Task<bool> ValidateCredentialsAsync(string identifier, string password, CancellationToken ct = default)
    {
        var realm = _config["Keycloak:Realm"] ?? "mondabet";
        var clientId = _config["Keycloak:ClientId"] ?? "identity-svc";
        var clientSecret = _config["Keycloak:ClientSecret"] ?? string.Empty;

        var tokenEndpoint = $"{_config["Keycloak:BaseUrl"]}/realms/{realm}/protocol/openid-connect/token";

        var body = new FormUrlEncodedContent([
            new("grant_type", "password"),
            new("client_id", clientId),
            new("client_secret", clientSecret),
            new("username", identifier),
            new("password", password),
            new("scope", "openid")
        ]);

        try
        {
            var response = await _httpClient.PostAsync(tokenEndpoint, body, ct);
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Keycloak credential validation failed for {Identifier}", identifier);
            return false;
        }
    }

    public async Task<IReadOnlyList<string>> GetUserRolesAsync(string keycloakSubject, CancellationToken ct = default)
    {
        var realm = _config["Keycloak:Realm"] ?? "mondabet";
        var adminToken = await GetAdminTokenAsync(ct);
        if (adminToken is null) return [];

        var url = $"{_config["Keycloak:BaseUrl"]}/admin/realms/{realm}/users/{keycloakSubject}/role-mappings/realm";

        _httpClient.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);

        try
        {
            var roles = await _httpClient.GetFromJsonAsync<KeycloakRole[]>(url, ct);
            return roles?.Select(r => r.Name).ToList() ?? [];
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get roles for user {Subject}", keycloakSubject);
            return [];
        }
    }

    /// <summary>
    /// FEATURE: creates the Keycloak user for a newly-provisioned tenant admin (see
    /// TenantCreatedConsumer). Uses the same admin-token pattern already proven by
    /// GetUserRolesAsync. Keycloak generates the user's id server-side; we read it back
    /// from the Location header of the 201 response rather than assuming Keycloak will
    /// accept a client-supplied id (that behavior isn't guaranteed across versions and
    /// would silently break login if wrong — reading the real id back is the documented,
    /// version-stable way to do this).
    /// </summary>
    public async Task<string?> CreateUserAsync(
        string email, string mobile, string temporaryPassword, CancellationToken ct = default)
    {
        var realm = _config["Keycloak:Realm"] ?? "mondabet";
        var adminToken = await GetAdminTokenAsync(ct);
        if (adminToken is null)
        {
            _logger.LogError("Could not obtain Keycloak admin token while creating user {Email}", email);
            return null;
        }

        var url = $"{_config["Keycloak:BaseUrl"]}/admin/realms/{realm}/users";
        var payload = new
        {
            username = email,
            email,
            enabled = true,
            emailVerified = false,
            attributes = new { mobile = new[] { mobile } },
            credentials = new[]
            {
                new { type = "password", value = temporaryPassword, temporary = true }
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);

        try
        {
            var response = await _httpClient.SendAsync(request, ct);
            if (response.StatusCode != System.Net.HttpStatusCode.Created)
            {
                _logger.LogError(
                    "Keycloak user creation failed for {Email}: {Status}", email, response.StatusCode);
                return null;
            }

            // Keycloak returns the new user's location as .../users/{id} — no body.
            var location = response.Headers.Location?.ToString();
            return location?.Split('/').LastOrDefault();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Keycloak user creation threw for {Email}", email);
            return null;
        }
    }

    public async Task<bool> AssignRealmRoleAsync(
        string keycloakSubject, string roleName, CancellationToken ct = default)
    {
        var realm = _config["Keycloak:Realm"] ?? "mondabet";
        var adminToken = await GetAdminTokenAsync(ct);
        if (adminToken is null) return false;

        var baseUrl = _config["Keycloak:BaseUrl"];

        try
        {
            // Realm roles must be assigned by id+name, not name alone — fetch the role
            // representation first.
            using var roleReq = new HttpRequestMessage(
                HttpMethod.Get, $"{baseUrl}/admin/realms/{realm}/roles/{roleName}");
            roleReq.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);
            var roleResp = await _httpClient.SendAsync(roleReq, ct);
            if (!roleResp.IsSuccessStatusCode)
            {
                _logger.LogError("Keycloak role '{Role}' not found in realm '{Realm}'", roleName, realm);
                return false;
            }
            var role = await roleResp.Content.ReadFromJsonAsync<KeycloakRole>(ct);
            if (role is null) return false;

            using var assignReq = new HttpRequestMessage(
                HttpMethod.Post,
                $"{baseUrl}/admin/realms/{realm}/users/{keycloakSubject}/role-mappings/realm")
            {
                Content = JsonContent.Create(new[] { role })
            };
            assignReq.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", adminToken);
            var assignResp = await _httpClient.SendAsync(assignReq, ct);
            return assignResp.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to assign role {Role} to user {Subject}", roleName, keycloakSubject);
            return false;
        }
    }

    private async Task<string?> GetAdminTokenAsync(CancellationToken ct)
    {
        var realm = "master";
        var url = $"{_config["Keycloak:BaseUrl"]}/realms/{realm}/protocol/openid-connect/token";

        var body = new FormUrlEncodedContent([
            new("grant_type", "client_credentials"),
            new("client_id", _config["Keycloak:AdminClientId"] ?? "admin-cli"),
            new("client_secret", _config["Keycloak:AdminClientSecret"] ?? string.Empty)
        ]);

        var response = await _httpClient.PostAsync(url, body, ct);
        if (!response.IsSuccessStatusCode) return null;

        var result = await response.Content.ReadFromJsonAsync<TokenResponse>(ct);
        return result?.AccessToken;
    }

    private record KeycloakRole(string Id, string Name);
    private record TokenResponse(string AccessToken)
    {
        [System.Text.Json.Serialization.JsonPropertyName("access_token")]
        public string AccessToken { get; init; } = AccessToken;
    }
}
