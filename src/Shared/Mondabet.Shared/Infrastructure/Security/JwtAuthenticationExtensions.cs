using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;

namespace Mondabet.Shared.Infrastructure.Security;

/// <summary>
/// BUG FIX: Mondabet.Identity.Api authenticates the user's credentials against Keycloak
/// but then mints its OWN access tokens, signed with an RSA key pair configured under
/// "Jwt:PrivateKeyPem" / "Jwt:PublicKeyPem" (see JwtTokenService). Keycloak is only the
/// credential store / identity provider here — it never signs the tokens that clients
/// actually use to call the platform's APIs.
///
/// Every other service, however, was configured with `options.Authority = Keycloak...`,
/// which makes the JWT Bearer handler fetch Keycloak's own JWKS and validate signatures
/// against Keycloak's keys. Since Identity.Api's tokens are signed with a DIFFERENT key,
/// none of those services could ever successfully validate a real access token — every
/// authenticated call downstream of Identity.Api would fail with 401.
///
/// This extension centralizes the correct validation logic (mirroring what Identity.Api
/// already did for its own /logout endpoint) so all services trust the SAME issuer/key
/// pair that actually signs the tokens. Falls back to Keycloak's JWKS only if
/// "Jwt:PublicKeyPem" has not been configured, to avoid breaking local/dev setups that
/// haven't provisioned the platform key pair yet.
/// </summary>
public static class JwtAuthenticationExtensions
{
    public static IServiceCollection AddMondabetJwtAuthentication(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                var publicKeyPem = configuration["Jwt:PublicKeyPem"];

                if (!string.IsNullOrEmpty(publicKeyPem))
                {
                    var rsa = RSA.Create();
                    rsa.ImportFromPem(publicKeyPem);

                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = new RsaSecurityKey(rsa),
                        ValidateIssuer = true,
                        ValidIssuer = configuration["Jwt:Issuer"],
                        ValidateAudience = true,
                        ValidAudience = configuration["Jwt:Audience"],
                        ValidateLifetime = true,
                        ClockSkew = TimeSpan.Zero
                    };
                }
                else
                {
                    // Dev/local fallback only — does NOT validate tokens minted by
                    // Identity.Api's JwtTokenService. Configure Jwt:PublicKeyPem
                    // (the public counterpart of Identity.Api's Jwt:PrivateKeyPem) in
                    // every environment where real login flows are exercised.
                    options.Authority = $"{configuration["Keycloak:BaseUrl"]}/realms/{configuration["Keycloak:Realm"]}";
                    options.RequireHttpsMetadata = environment.IsProduction();
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateAudience = false,
                        ClockSkew = TimeSpan.Zero
                    };
                }
            });

        return services;
    }
}
