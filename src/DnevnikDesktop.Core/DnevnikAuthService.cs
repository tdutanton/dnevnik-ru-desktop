using System.Net;
using System.Net.Http.Headers;

namespace DnevnikDesktop.Core;

/// <summary>
/// Вход через официальную страницу login.dnevnik.ru. Пароль передаётся только
/// POST-запросом на HTTPS и нигде не сохраняется. Публичная документация API
/// описывает OAuth2; HTML-форма входа — официальный, но не документированный
/// как API интерфейс, поэтому возможны капча и дополнительные проверки.
/// </summary>
public sealed class DnevnikAuthService : IDisposable
{
    private static readonly HashSet<HttpStatusCode> RedirectCodes =
    [
        HttpStatusCode.MovedPermanently,
        HttpStatusCode.Found,
        HttpStatusCode.SeeOther,
        HttpStatusCode.TemporaryRedirect,
        HttpStatusCode.PermanentRedirect
    ];

    private readonly HttpClient _http;
    private readonly string _clientId;
    private bool _loginPageLoaded;
    private LoginPageState? _pageState;

    public DnevnikAuthService(string? clientId = null, HttpMessageHandler? handler = null)
    {
        _clientId = string.IsNullOrWhiteSpace(clientId)
            ? Environment.GetEnvironmentVariable("DNEVNIK_CLIENT_ID") ?? DnevnikDefaults.PublicClientId
            : clientId.Trim();

        if (handler is null)
        {
            var cookies = new CookieContainer();
            handler = new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseCookies = true,
                CookieContainer = cookies,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate |
                                         DecompressionMethods.Brotli
            };
        }

        _http = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(40)
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(DnevnikDefaults.UserAgent);
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
    }

    public string ClientId => _clientId;

    public Uri OAuthUri => DnevnikDefaults.BuildOAuthUri(_clientId);

    public async Task<AuthSession> LoginAsync(
        string login,
        string password,
        string? captchaText = null,
        string? captchaId = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(login))
            throw new DnevnikAuthException("Введите логин.");
        if (string.IsNullOrEmpty(password))
            throw new DnevnikAuthException("Введите пароль.");

        if (!_loginPageLoaded)
            await LoadLoginPageAsync(cancellationToken).ConfigureAwait(false);

        using var response = await PostLoginAsync(login.Trim(), password, captchaText, captchaId, cancellationToken)
            .ConfigureAwait(false);

        return await CompleteLoginAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public static string? ExtractToken(string? text)
    {
        return TokenParser.TryFromText(text, out var token) ? token : null;
    }

    private async Task LoadLoginPageAsync(CancellationToken cancellationToken)
    {
        var loginUri = new Uri(
            $"{DnevnikDefaults.LoginBaseUrl}/login/?ReturnUrl={Uri.EscapeDataString(OAuthUri.ToString())}");

        HttpResponseMessage response;
        try
        {
            response = await _http.GetAsync(loginUri, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            throw new DnevnikAuthException(
                "Не удалось подключиться к login.dnevnik.ru. Проверьте интернет и повторите.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new DnevnikAuthException("Страница входа Дневник.ру не ответила вовремя.", exception);
        }

        using (response)
        {
            var body = await ReadBodyAsync(response, cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
                throw new DnevnikAuthException(
                    response.StatusCode == HttpStatusCode.TooManyRequests
                        ? "Слишком много запросов к странице входа. Подождите и повторите."
                        : "Страница входа Дневник.ру недоступна. Попробуйте позже.");

            var state = LoginPageParser.Parse(body);
            _pageState = state;
            _loginPageLoaded = true;

            if (state.CaptchaRequired)
                throw await CreateCaptchaExceptionAsync(state).ConfigureAwait(false);
        }
    }

    private async Task<HttpResponseMessage> PostLoginAsync(
        string login,
        string password,
        string? captchaText,
        string? captchaId,
        CancellationToken cancellationToken)
    {
        var fields = new Dictionary<string, string>
        {
            ["ReturnUrl"] = OAuthUri.ToString(),
            ["login"] = login,
            ["password"] = password,
            ["FingerprintId"] = string.Empty
        };

        if (!string.IsNullOrWhiteSpace(captchaText))
        {
            fields["Captcha.Input"] = captchaText.Trim();
            fields["Captcha.Id"] = captchaId ?? _pageState?.CaptchaId ?? string.Empty;
        }

        using var content = new FormUrlEncodedContent(fields);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{DnevnikDefaults.LoginBaseUrl}/login/")
        {
            Content = content
        };
        request.Headers.Referrer = new Uri($"{DnevnikDefaults.LoginBaseUrl}/login/");
        request.Headers.Accept.Clear();
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));

        try
        {
            return await _http.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (HttpRequestException exception)
        {
            throw new DnevnikAuthException(
                "Не удалось отправить данные входа. Проверьте интернет и повторите.", exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new DnevnikAuthException("Сервер входа Дневник.ру не ответил вовремя.", exception);
        }
    }

    private async Task<AuthSession> CompleteLoginAsync(
        HttpResponseMessage initialResponse,
        CancellationToken cancellationToken)
    {
        var current = initialResponse;
        try
        {
            for (var hop = 0; hop < 12; hop++)
            {
                if (TryBuildSession(current.RequestMessage?.RequestUri, out var session))
                    return session;

                var location = current.Headers.Location;
                if (location is not null)
                {
                    var next = ResolveLocation(current, location);
                    if (!IsAllowedDnevnikHost(next))
                        throw new DnevnikAuthException("Дневник.ру перенаправил вход на недопустимый адрес.");
                    if (TryBuildSession(next, out session))
                        return session;
                    if (TryBuildError(next))
                        throw new DnevnikAuthException("Доступ к приложению отклонён на стороне Дневник.ру.");
                }

                if (!RedirectCodes.Contains(current.StatusCode) || location is null)
                    break;

                var nextUri = ResolveLocation(current, location);
                if (!IsAllowedDnevnikHost(nextUri))
                    throw new DnevnikAuthException("Дневник.ру перенаправил вход на недопустимый адрес.");

                HttpResponseMessage nextResponse;
                try
                {
                    nextResponse = await _http.GetAsync(nextUri, cancellationToken).ConfigureAwait(false);
                }
                catch (HttpRequestException exception)
                {
                    throw new DnevnikAuthException(
                        "Не удалось завершить вход: нет связи с login.dnevnik.ru.", exception);
                }
                catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new DnevnikAuthException("Сервер входа Дневник.ру не ответил вовремя.", exception);
                }

                if (!ReferenceEquals(current, initialResponse))
                    current.Dispose();
                current = nextResponse;
            }

            var body = await ReadBodyAsync(current, cancellationToken).ConfigureAwait(false);

            if (TokenParser.TryFromText(body, out var embeddedToken) && !string.IsNullOrWhiteSpace(embeddedToken))
                return new AuthSession(embeddedToken);

            var state = LoginPageParser.Parse(body);
            _pageState = state;

            if (state.CaptchaRequired)
                throw await CreateCaptchaExceptionAsync(state).ConfigureAwait(false);

            if (state.RequiresConsent)
                throw new DnevnikAuthException(
                    "Дневник.ру просит подтвердить доступ. Используйте кнопку «Войти через браузер».");

            if (state.HasErrors)
                throw new DnevnikAuthException(LoginPageParser.GetErrorMessage(state));

            if (current.StatusCode == HttpStatusCode.TooManyRequests)
                throw new DnevnikAuthException("Слишком много попыток входа. Подождите и повторите.");

            if (current.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new DnevnikAuthException("Дневник.ру отклонил вход. Проверьте логин и пароль.");

            throw new DnevnikAuthException(
                "Не удалось получить токен. Возможно, изменился способ входа — попробуйте вход через браузер.");
        }
        finally
        {
            if (!ReferenceEquals(current, initialResponse))
                current.Dispose();
        }
    }

    private bool TryBuildSession(Uri? uri, out AuthSession session)
    {
        session = null!;
        if (!TokenParser.TryFromUri(uri, out var extraction))
            return false;

        if (!extraction.HasAccessToken)
            return false;

        session = new AuthSession(
            extraction.AccessToken!,
            expiresIn: extraction.ExpiresIn,
            refreshToken: extraction.RefreshToken);
        return true;
    }

    private static bool TryBuildError(Uri? uri)
    {
        return TokenParser.TryFromUri(uri, out var extraction) && extraction.HasError;
    }

    private async Task<CaptchaRequiredException> CreateCaptchaExceptionAsync(LoginPageState state)
    {
        var image = await TryDownloadCaptchaAsync(state.CaptchaImageUrl).ConfigureAwait(false);
        var message = state.IsWrongCaptcha
            ? "Неверный код с картинки. Попробуйте ещё раз."
            : "Дневник.ру требует ввести код с картинки.";

        if (image is null)
            message += " Картинку загрузить не удалось; можно войти через браузер и вставить токен.";

        return new CaptchaRequiredException(message, state.CaptchaId, image);
    }

    private async Task<byte[]?> TryDownloadCaptchaAsync(string? imageUrl)
    {
        if (string.IsNullOrWhiteSpace(imageUrl) ||
            !Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(uri.Host, "login.dnevnik.ru", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Accept.Clear();
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("image/*"));
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return null;

            if (response.Content.Headers.ContentLength is > 2 * 1024 * 1024)
                return null;

            var bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            return bytes.Length is > 0 and <= 2 * 1024 * 1024 ? bytes : null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (TaskCanceledException)
        {
            return null;
        }
    }

    private static async Task<string> ReadBodyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            return string.Empty;
        }
    }

    private static Uri ResolveLocation(HttpResponseMessage response, Uri location)
    {
        if (location.IsAbsoluteUri)
            return location;

        var baseUri = response.RequestMessage?.RequestUri ?? new Uri(DnevnikDefaults.LoginBaseUrl);
        return new Uri(baseUri, location);
    }

    private static bool IsAllowedDnevnikHost(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps &&
        (string.Equals(uri.Host, "dnevnik.ru", StringComparison.OrdinalIgnoreCase) ||
         uri.Host.EndsWith(".dnevnik.ru", StringComparison.OrdinalIgnoreCase));

    public void Dispose() => _http.Dispose();
}
