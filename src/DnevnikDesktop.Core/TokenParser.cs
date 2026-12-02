using System.Text.RegularExpressions;

namespace DnevnikDesktop.Core;

/// <summary>Разобранный ответ OAuth2. Не журналируется и не показывается целиком.</summary>
public sealed class TokenExtraction
{
    public string? AccessToken { get; init; }
    public long? ExpiresIn { get; init; }
    public string? RefreshToken { get; init; }
    public string? Error { get; init; }
    public string? ErrorDescription { get; init; }

    public bool HasAccessToken => !string.IsNullOrWhiteSpace(AccessToken);
    public bool HasError => !string.IsNullOrWhiteSpace(Error) || !string.IsNullOrWhiteSpace(ErrorDescription);
}

public static partial class TokenParser
{
    public static bool TryFromUri(Uri? uri, out TokenExtraction extraction)
    {
        extraction = new TokenExtraction();
        if (uri is null)
            return false;

        // OAuth2 с response_type=token передаёт токен во фрагменте, но некоторые
        // прокси/редиректы могут перенести его в query. Проверяем оба варианта.
        var raw = uri.OriginalString;
        var hashIndex = raw.IndexOf('#');
        var fragment = hashIndex >= 0 ? raw[(hashIndex + 1)..] : null;

        if (!string.IsNullOrEmpty(fragment) && TryParsePairs(fragment, out extraction))
            return true;

        var queryIndex = raw.IndexOf('?');
        if (queryIndex >= 0)
        {
            var end = hashIndex > queryIndex ? hashIndex : raw.Length;
            var query = raw[(queryIndex + 1)..end];
            if (TryParsePairs(query, out extraction))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Достаёт токен из вставленного текста: полного URL после входа, фрагмента
    /// "#access_token=..." или просто значения токена.
    /// </summary>
    public static bool TryFromText(string? text, out string? token)
    {
        token = null;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var value = text.Trim();
        if (value.Length >= 20 && value.Length <= 8192 &&
            !value.Any(char.IsWhiteSpace) &&
            !value.Contains('=') &&
            !value.Contains('#'))
        {
            token = value;
            return true;
        }

        var match = AccessTokenRegex().Match(value);
        if (match.Success)
        {
            var candidate = Uri.UnescapeDataString(match.Groups[1].Value);
            if (!string.IsNullOrWhiteSpace(candidate))
            {
                token = candidate;
                return true;
            }
        }

        return false;
    }

    private static bool TryParsePairs(string raw, out TokenExtraction extraction)
    {
        extraction = new TokenExtraction();

        string? accessToken = null;
        string? refreshToken = null;
        string? error = null;
        string? errorDescription = null;
        long? expiresIn = null;

        foreach (var pair in raw.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=');
            if (separator <= 0)
                continue;

            var key = Uri.UnescapeDataString(pair[..separator]);
            var value = Uri.UnescapeDataString(pair[(separator + 1)..]);

            switch (key)
            {
                case "access_token":
                    accessToken = value;
                    break;
                case "refresh_token":
                    refreshToken = value;
                    break;
                case "expires_in":
                    if (long.TryParse(value, out var seconds))
                        expiresIn = seconds;
                    break;
                case "error":
                    error = value;
                    break;
                case "error_description":
                    errorDescription = value;
                    break;
            }
        }

        if (string.IsNullOrWhiteSpace(accessToken) &&
            string.IsNullOrWhiteSpace(error) &&
            string.IsNullOrWhiteSpace(errorDescription))
        {
            return false;
        }

        extraction = new TokenExtraction
        {
            AccessToken = accessToken,
            RefreshToken = refreshToken,
            ExpiresIn = expiresIn,
            Error = error,
            ErrorDescription = errorDescription
        };
        return true;
    }

    [GeneratedRegex(@"(?:^|[#?&])access_token=([^&#\s""'<>]+)", RegexOptions.IgnoreCase)]
    private static partial Regex AccessTokenRegex();
}
