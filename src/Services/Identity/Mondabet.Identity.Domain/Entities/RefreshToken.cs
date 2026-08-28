using System.Security.Cryptography;
using System.Text;
using Mondabet.Shared.Domain;

namespace Mondabet.Identity.Domain.Entities;

public class RefreshToken : BaseEntity
{
    public Guid UserId { get; private set; }

    /// <summary>SHA-256 hash of the raw refresh token — see <see cref="Hash"/>.</summary>
    public string Token { get; private set; } = default!;

    public DateTime ExpiresAt { get; private set; }
    public DateTime? RevokedAt { get; private set; }
    public string? DeviceId { get; private set; }

    /// <summary>SHA-256 hash of the raw replacement token (audit trail only).</summary>
    public string? ReplacedByToken { get; private set; }

    public bool IsExpired => DateTime.UtcNow >= ExpiresAt;
    public bool IsRevoked => RevokedAt is not null;
    public bool IsActive => !IsRevoked && !IsExpired;

    protected RefreshToken() { }

    /// <summary>
    /// SECURITY FIX: refresh tokens were previously stored in plaintext, so any leak of
    /// the database (backup, replica, injection, etc.) would hand out every active
    /// session directly — full account takeover with no expiry protection beyond the
    /// token's own TTL. Only a SHA-256 hash of the raw token is persisted; the raw value
    /// is known only to the client and never written to storage.
    /// </summary>
    public static RefreshToken Create(Guid userId, string rawToken, int expiryDays, string? deviceId = null)
        => new()
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            Token = Hash(rawToken),
            ExpiresAt = DateTime.UtcNow.AddDays(expiryDays),
            DeviceId = deviceId
        };

    public void Revoke(string? replacedByRawToken = null)
    {
        RevokedAt = DateTime.UtcNow;
        ReplacedByToken = replacedByRawToken is null ? null : Hash(replacedByRawToken);
    }

    /// <summary>Deterministic SHA-256 hash used both to store and to look up tokens.</summary>
    public static string Hash(string rawToken)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
}
