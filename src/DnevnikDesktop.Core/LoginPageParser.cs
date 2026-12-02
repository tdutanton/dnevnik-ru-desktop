using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DnevnikDesktop.Core;

public sealed class LoginPageState
{
    public bool HasErrors { get; init; }
    public string? ErrorCode { get; init; }
    public bool IsWrongCaptcha { get; init; }
    public bool ExceededAttempts { get; init; }
    public bool CaptchaVisible { get; init; }
    public string? CaptchaId { get; init; }
    public string? CaptchaImageUrl { get; init; }
    public bool RequiresConsent { get; init; }
    public string? ErrorMessage { get; init; }

    public bool CaptchaRequired => CaptchaVisible || IsWrongCaptcha;
}

/// <summary>Разбор официальной HTML-страницы login.dnevnik.ru.</summary>
public static partial class LoginPageParser
{
    public static LoginPageState Parse(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
            return new LoginPageState();

        var payloads = FindJsonPayloads(html);
        var loginJson = FindPayload(payloads, "hasErrors");
        var imageJson = FindPayload(payloads, "imagePart");

        var hasErrors = GetBool(loginJson, "hasErrors");
        var errorCode = GetString(loginJson, "firstErrorText");
        var isWrongCaptcha = GetBool(loginJson, "isWrongCaptcha");
        var exceededAttempts = GetBool(loginJson, "exceededAttempts");

        var captchaVisible = IsCaptchaVisible(html);
        var captchaId = FindCaptchaId(html) ??
                        GetString(loginJson, "captchaWrapperId") ??
                        GetString(imageJson, "id");
        var imageUrl = FindCaptchaImageUrl(imageJson, captchaId);

        var requiresConsent = !hasErrors &&
                              html.Contains("Разрешить", StringComparison.OrdinalIgnoreCase) &&
                              html.Contains("доступ", StringComparison.OrdinalIgnoreCase);

        return new LoginPageState
        {
            HasErrors = hasErrors,
            ErrorCode = errorCode,
            IsWrongCaptcha = isWrongCaptcha,
            ExceededAttempts = exceededAttempts,
            CaptchaVisible = captchaVisible,
            CaptchaId = captchaId,
            CaptchaImageUrl = imageUrl,
            RequiresConsent = requiresConsent,
            ErrorMessage = hasErrors ? ExtractHumanError(html) : null
        };
    }

    public static string GetErrorMessage(LoginPageState state)
    {
        if (state.ExceededAttempts)
            return "Слишком много неудачных попыток. Подождите или войдите через браузер.";

        if (state.IsWrongCaptcha)
            return "Неверный код с картинки.";

        if (state.HasErrors)
        {
            if (state.ErrorMessage?.Contains("госуслуг", StringComparison.OrdinalIgnoreCase) == true)
            {
                return "Для этой учётной записи вход по паролю отключён. Нажмите «Войти через браузер», выберите «Войти через Госуслуги», затем вставьте access_token в поле ниже.";
            }

            return state.ErrorCode switch
            {
                "login.login.error.emailorpassword" => "Неверный логин или пароль.",
                "login.login.error.empty" or "login.login.error.emptyfields" => "Введите логин и пароль.",
                "login.login.error.blocked" => "Учётная запись заблокирована. Обратитесь в школу.",
                _ when !string.IsNullOrWhiteSpace(state.ErrorMessage) => state.ErrorMessage,
                _ => "Не удалось войти. Проверьте логин и пароль."
            };
        }

        if (state.RequiresConsent)
            return "Требуется подтвердить доступ приложению. Используйте вход через браузер.";

        return "Не удалось войти. Дневник.ру не вернул токен доступа.";
    }

    private static List<JsonElement> FindJsonPayloads(string html)
    {
        var result = new List<JsonElement>();
        foreach (Match match in JsonParseRegex().Matches(html))
        {
            var decoded = DecodeHexEscapes(match.Groups["data"].Value);
            if (decoded.Length < 2 || (decoded[0] != '{' && decoded[0] != '['))
                continue;

            try
            {
                using var document = JsonDocument.Parse(decoded);
                result.Add(document.RootElement.Clone());
            }
            catch (JsonException)
            {
                // На странице бывают не относящиеся к делу JSON-фрагменты.
            }
        }

        return result;
    }

    private static JsonElement? FindPayload(IEnumerable<JsonElement> payloads, string property)
    {
        foreach (var payload in payloads)
        {
            if (payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty(property, out _))
                return payload;
        }

        return null;
    }

    private static string DecodeHexEscapes(string value) =>
        HexEscapeRegex().Replace(value, match => ((char)Convert.ToInt32(match.Groups[1].Value, 16)).ToString());

    private static bool IsCaptchaVisible(string html)
    {
        var match = CaptchaContainerRegex().Match(html);
        if (!match.Success)
            return false;

        return !match.Groups["class"].Value.Contains("login__body__captcha_hidden", StringComparison.Ordinal);
    }

    private static string? FindCaptchaId(string html)
    {
        var match = CaptchaIdRegex().Match(html);
        if (match.Success && !string.IsNullOrWhiteSpace(match.Groups["id"].Value))
            return match.Groups["id"].Value.Trim();

        return null;
    }

    private static string? FindCaptchaImageUrl(JsonElement? imageJson, string? captchaId)
    {
        var part = GetString(imageJson, "imagePart");
        var id = GetString(imageJson, "id") ?? captchaId;

        if (!string.IsNullOrWhiteSpace(part) && !string.IsNullOrWhiteSpace(id) &&
            Uri.TryCreate(part + id, UriKind.Absolute, out var uri) &&
            uri.Scheme == Uri.UriSchemeHttps &&
            string.Equals(uri.Host, "login.dnevnik.ru", StringComparison.OrdinalIgnoreCase))
        {
            return uri.ToString();
        }

        return !string.IsNullOrWhiteSpace(captchaId)
            ? $"https://login.dnevnik.ru/captcha/true/{Uri.EscapeDataString(captchaId)}"
            : null;
    }

    private static string? ExtractHumanError(string html)
    {
        var match = ErrorMessageRegex().Match(html);
        if (!match.Success)
            return null;

        var text = WebUtility.HtmlDecode(TagRegex().Replace(match.Groups["text"].Value, " "));
        text = WhitespaceRegex().Replace(text, " ").Trim();
        return text.Length is > 0 and < 300 ? text : null;
    }

    private static bool GetBool(JsonElement? element, string property)
    {
        return element?.TryGetProperty(property, out var value) == true &&
               value.ValueKind == JsonValueKind.True;
    }

    private static string? GetString(JsonElement? element, string property)
    {
        if (element?.TryGetProperty(property, out var value) != true || value.ValueKind != JsonValueKind.String)
            return null;

        var result = value.GetString();
        return string.IsNullOrWhiteSpace(result) ? null : result.Trim();
    }

    [GeneratedRegex(@"JSON\.parse\('(?<data>(?:\\.|[^'])*)'\)", RegexOptions.Singleline)]
    private static partial Regex JsonParseRegex();

    [GeneratedRegex(@"\\x([0-9a-fA-F]{2})")]
    private static partial Regex HexEscapeRegex();

    [GeneratedRegex(@"<div\s+[^>]*class=""(?<class>[^""]*login__body__captcha[^""]*)""", RegexOptions.IgnoreCase)]
    private static partial Regex CaptchaContainerRegex();

    [GeneratedRegex(@"name=""Captcha\.Id""[^>]*value=""(?<id>[^""]*)""|value=""(?<id>[^""]*)""[^>]*name=""Captcha\.Id""", RegexOptions.IgnoreCase)]
    private static partial Regex CaptchaIdRegex();

    [GeneratedRegex(@"<div\s+class=""[^""]*login__body__hint_error-message[^""]*"">(?<text>.*?)</div>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ErrorMessageRegex();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
