using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Mondabet.Identity.Application.Interfaces;

namespace Mondabet.Identity.Infrastructure.Services;

public class TenantStatusService : ITenantStatusService
{
    private readonly HttpClient _client;
    private readonly IConfiguration _config;
    private readonly ILogger<TenantStatusService> _logger;

    public TenantStatusService(
        HttpClient client, IConfiguration config, ILogger<TenantStatusService> logger)
    {
        _client = client;
        _config = config;
        _logger = logger;
    }

    public async Task<TenantStatus?> GetStatusAsync(Guid tenantId, CancellationToken ct = default)
    {
        var apiKey = _config["Internal:ApiKey"];
        if (string.IsNullOrEmpty(apiKey))
        {
            _logger.LogError("Internal:ApiKey is not configured — cannot check tenant subscription status.");
            return null;
        }

        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get, $"/internal/tenants/{tenantId}/status");
            request.Headers.Add("X-Internal-Key", apiKey);

            var response = await _client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Tenant status check for {TenantId} returned {Status}", tenantId, response.StatusCode);
                return null;
            }

            return await response.Content.ReadFromJsonAsync<TenantStatus>(cancellationToken: ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Tenant status check failed for {TenantId}", tenantId);
            return null;
        }
    }
}
