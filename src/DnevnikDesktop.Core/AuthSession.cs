namespace DnevnikDesktop.Core;

/// <summary>Результат успешного входа. Токен — секрет, поэтому ToString его не раскрывает.</summary>
public sealed class AuthSession
{
    public AuthSession(string accessToken, long? userId = null, long? expiresIn = null, string? refreshToken = null)
    {
        AccessToken = accessToken;
        UserId = userId;
        ExpiresIn = expiresIn;
        RefreshToken = refreshToken;
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public string AccessToken { get; }
    public long? UserId { get; }
    public long? ExpiresIn { get; }
    public string? RefreshToken { get; }
    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset? ExpiresAt => ExpiresIn is > 0 ? CreatedAt.AddSeconds(ExpiresIn.Value) : null;

    public bool IsExpired => ExpiresAt is { } expiresAt && expiresAt <= DateTimeOffset.UtcNow.AddMinutes(1);

    public override string ToString() =>
        $"AuthSession {{ UserId = {UserId?.ToString() ?? "—"}, ExpiresIn = {ExpiresIn?.ToString() ?? "—"} }}";
}
