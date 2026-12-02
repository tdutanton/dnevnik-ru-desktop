namespace DnevnikDesktop.Core;

public static class DnevnikDefaults
{
    /// <summary>Официальный REST API Дневник.ру (версия 2.0).</summary>
    public const string ApiBaseUrl = "https://api.dnevnik.ru/v2/";

    /// <summary>Официальный сервер входа.</summary>
    public const string LoginBaseUrl = "https://login.dnevnik.ru";

    /// <summary>Страница OAuth2-авторизации.</summary>
    public const string OAuthUrl = "https://login.dnevnik.ru/oauth2";

    /// <summary>Официальная документация API.</summary>
    public const string ApiDocumentationUrl = "https://api.dnevnik.ru/";

    public const string SwaggerUrl = "https://api.dnevnik.ru/partners/swagger/ui/index";

    /// <summary>
    /// Публичный client_id из открытых примеров клиентов Дневник.ру. Это не секрет:
    /// он виден в URL авторизации. Документация API не подтверждает его официальный
    /// статус и не гарантирует работоспособность. Для собственного приложения
    /// зарегистрируйте client_id и задайте его через DNEVNIK_CLIENT_ID.
    /// </summary>
    public const string PublicClientId = "b8006d75-70a9-4291-885c-13d8511bb2ae";

    /// <summary>Права, необходимые для профиля, данных ребёнка и успеваемости.</summary>
    public const string DefaultScope = "CommonInfo,FriendsAndRelatives,EducationalInfo";

    public const string ProductName = "Дневник.ру Desktop";

    public const string UserAgent = "DnevnikDesktop/1.0 (+https://github.com/tdutanton/dnevnik-ru-desktop)";

    public static Uri BuildOAuthUri(string clientId, string scope = DefaultScope)
    {
        if (string.IsNullOrWhiteSpace(clientId))
            throw new ArgumentException("Не задан client_id OAuth-приложения.", nameof(clientId));

        var url = $"{OAuthUrl}?response_type=token" +
                  $"&client_id={Uri.EscapeDataString(clientId.Trim())}" +
                  $"&scope={Uri.EscapeDataString(scope)}";
        return new Uri(url, UriKind.Absolute);
    }
}
