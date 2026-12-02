using System.Net;
using System.Text;
using DnevnikDesktop.Core;
using DnevnikDesktop.Core.Models;

Console.OutputEncoding = Encoding.UTF8;

var failures = new List<string>();
var passed = 0;

void Check(string name, bool condition)
{
    if (condition)
    {
        passed++;
        Console.WriteLine($"PASS  {name}");
    }
    else
    {
        failures.Add(name);
        Console.WriteLine($"FAIL  {name}");
    }
}

// --- TokenParser ---
Check("token: fragment",
    TokenParser.TryFromUri(new Uri("https://login.dnevnik.ru/done#access_token=abc123&expires_in=3600&refresh_token=ref"),
        out var frag) && frag.AccessToken == "abc123" && frag.ExpiresIn == 3600 && frag.RefreshToken == "ref");

Check("token: query",
    TokenParser.TryFromUri(new Uri("https://example.test/cb?access_token=qwerty&expires_in=60"),
        out var query) && query.AccessToken == "qwerty" && query.ExpiresIn == 60);

Check("token: error",
    TokenParser.TryFromUri(new Uri("https://example.test/cb#error=access_denied&error_description=denied"),
        out var error) && error.HasError && error.Error == "access_denied");

Check("token: from full URL text",
    TokenParser.TryFromText("https://login.dnevnik.ru/done#access_token=abc123&state=x", out var fromText) &&
    fromText == "abc123");

Check("token: raw value",
    TokenParser.TryFromText("b8006d75-70a9-4291-885c-13d8511bb2ae", out var raw) &&
    raw == "b8006d75-70a9-4291-885c-13d8511bb2ae");

Check("token: empty rejected", !TokenParser.TryFromText("", out _));

// --- TextSanitizer ---
Check("text: html stripped",
    TextSanitizer.ToPlainText("<p>Hello <b>world</b></p><br>second") == "Hello world second");
Check("text: entities decoded",
    TextSanitizer.ToPlainText("&laquo;Тест&raquo; &amp; ещё") == "«Тест» & ещё");
Check("text: length cap",
    TextSanitizer.ToPlainText(new string('x', 100), 10).Length <= 10);

// --- LoginPageParser: реальный фрагмент страницы ошибки (без секретов) ---
const string errorHtml = """
<div class="login__body__captcha login__body__captcha_hidden">
  <input name="Captcha.Id" class="captcha__value" type="hidden" value="id-123">
</div>
<script>
require(['Login/Login'], function () { for(var i = 0, l = arguments.length; i < l; i += 1) { arguments[i](JSON.parse('\x7b\x22hasErrors\x22\x3atrue,\x22firstErrorText\x22\x3a\x22login.login.error.emailorpassword\x22,\x22isWrongCaptcha\x22\x3afalse,\x22exceededAttempts\x22\x3afalse,\x22captchaWrapperId\x22\x3a\x22id-123\x22\x7d')); } });
</script>
""";
var state = LoginPageParser.Parse(errorHtml);
Check("login page: error parsed", state.HasErrors && state.ErrorCode == "login.login.error.emailorpassword");
Check("login page: message", LoginPageParser.GetErrorMessage(state) == "Неверный логин или пароль.");
Check("login page: captcha hidden", !state.CaptchaVisible && state.CaptchaId == "id-123");

const string captchaHtml = """
<div class="login__body__captcha login__form_shown">
  <input name="Captcha.Id" class="captcha__value" type="hidden" value="id-abc">
  <img class="captcha__image">
</div>
<script>require(['Captcha/Captcha'], function () { arguments[0](JSON.parse('\x7b\x22imagePart\x22\x3a\x22https:\x2f\x2flogin.dnevnik.ru\x2fcaptcha\x2ftrue\x2f\x22,\x22id\x22\x3a\x22id-abc\x22\x7d')); });</script>
""";
var captchaState = LoginPageParser.Parse(captchaHtml);
Check("login page: captcha visible", captchaState.CaptchaVisible);
Check("login page: captcha id", captchaState.CaptchaId == "id-abc");
Check("login page: captcha image url",
    captchaState.CaptchaImageUrl == "https://login.dnevnik.ru/captcha/true/id-abc");

const string gosuslugiHtml = """
<div class="login__body__hint_error-message">
  <div class="message">Вам доступен вход в Дневник.ру только через портал госуслуг. Пожалуйста, используйте метод авторизации "Войти через госуслуги".</div>
</div>
<script>require(['Login/Login'], function () { arguments[0](JSON.parse('\x7b\x22hasErrors\x22\x3atrue,\x22firstErrorText\x22\x3a\x22login.login.error.emailorpassword\x22\x7d')); });</script>
""";
var gosuslugiState = LoginPageParser.Parse(gosuslugiHtml);
Check("login page: gosuslugi policy detected",
    LoginPageParser.GetErrorMessage(gosuslugiState).Contains("Госуслуги", StringComparison.OrdinalIgnoreCase));

// --- API client: заголовок, query и десериализация ---
var apiHandler = new FakeHandler(request =>
{
    if (request.RequestUri!.AbsolutePath.EndsWith("/users/me/context"))
    {
        return Json("""
        {
          "userId": 10, "personId": 20, "roles": ["EduParent"],
          "children": [{"personId": 30, "lastName": "Иванов", "firstName": "Пётр", "groupIds": [40], "schoolIds": [50]}],
          "schools": [{"id": 50, "name": "Школа №1", "groupIds": [40]}],
          "eduGroups": [{"id": 40, "name": "7А", "type": "Grade", "status": "Active", "studyYear": 2026,
                         "subjects": [{"id": 100, "name": "Математика"}]}]
        }
        """);
    }

    if (request.RequestUri!.AbsolutePath.Contains("/schedules"))
    {
        return Json("""
        {
          "days": [{
            "date": "2026-12-02T00:00:00",
            "lessons": [{"id": 1, "number": 1, "subjectId": 100, "hours": "08:30-09:10",
                         "place": "каб. 12", "status": "Cancelled", "teachers": [7]}],
            "subjects": [{"id": 100, "name": "Математика"}],
            "teachers": [{"person": {"id": 7, "lastName": "Петрова", "firstName": "Анна"}, "role": "учитель"}],
            "homeworks": [{"id": 2, "lesson": 1, "text": "<b>Параграф 5</b>", "targetDate": "2026-12-03T00:00:00"}]
          }]
        }
        """);
    }

    if (request.RequestUri!.AbsolutePath.EndsWith("/persons/30/edu-groups"))
    {
        return Json("""
        [{"id": 40, "schoolID": 50, "name": "7А", "type": "Grade", "status": "Active",
          "studyyear": 2026, "subjects": [{"id": 100, "name": "Математика"}]}]
        """);
    }

    return Json("{}");
});

using var api = new DnevnikApiClient(new HttpClient(apiHandler) { BaseAddress = new Uri("https://api.dnevnik.ru/v2/") });
api.SetAccessToken("secret-token");
var context = await api.GetContextAsync();
Check("api: context parsed", context.PersonId == 20 && context.Children.Count == 1 && context.EduGroups[0].Subjects[0].Name == "Математика");
Check("api: token header", apiHandler.LastRequest?.Headers.TryGetValues("Access-Token", out var values) == true && values!.Single() == "secret-token");

var schedule = await api.GetScheduleAsync(30, 40, new DateOnly(2026, 12, 2), new DateOnly(2026, 12, 8));
Check("api: schedule parsed", schedule.Days.Count == 1 && schedule.Days[0].Lessons[0].IsCancelled);
Check("api: query dates", apiHandler.LastRequest!.RequestUri!.Query.Contains("startDate=2026-12-02") &&
                             apiHandler.LastRequest.RequestUri.Query.Contains("endDate=2026-12-08"));
Check("api: homework html in source", schedule.Days[0].Homeworks[0].Text!.Contains("<b>"));

var personGroups = await api.GetPersonEduGroupsAsync(30);
Check("api: person edu-groups are objects", personGroups.Count == 1 && personGroups[0].Id == 40 &&
                                               personGroups[0].SchoolId == 50);

// --- API client: 401 ---
var unauthorizedHandler = new FakeHandler(_ =>
    new HttpResponseMessage(HttpStatusCode.Unauthorized)
    {
        Content = new StringContent("""{"type":"tokenRequired","description":"You must supply valid token"}""", Encoding.UTF8, "application/json")
    });
using var api401 = new DnevnikApiClient(new HttpClient(unauthorizedHandler) { BaseAddress = new Uri("https://api.dnevnik.ru/v2/") });
api401.SetAccessToken("bad");
try
{
    await api401.GetMeAsync();
    Check("api: 401 throws", false);
}
catch (DnevnikApiException exception)
{
    Check("api: 401 throws", exception.StatusCode == HttpStatusCode.Unauthorized && exception.ApiErrorType == "tokenRequired");
}

// --- API client: null в необязательных числовых/списочных полях не роняет ответ ---
var nullFieldsHandler = new FakeHandler(request =>
{
    if (request.RequestUri!.AbsolutePath.EndsWith("/users/me/context"))
    {
        return Json("""
        {"userId":1,"personId":2,"roles":["EduParent"],
         "children":[{"personId":3,"groupIds":[10],"schoolIds":[20]}],
         "schools":[{"id":20,"name":"Школа"}],
         "eduGroups":[{"id":10,"name":"7А","type":"Grade","status":"Active","timetable":null,"subjects":null}]}
        """);
    }

    return Json("""
    {"days":[{"date":"2026-12-02T00:00:00","lessons":[],"subjects":[],
      "works":[{"id":1,"text":"task","maxMarkValue":null,"isImportant":null}]}]}
    """);
});
using var nullApi = new DnevnikApiClient(new HttpClient(nullFieldsHandler) { BaseAddress = new Uri("https://api.dnevnik.ru/v2/") });
nullApi.SetAccessToken("token");
var nullContext = await nullApi.GetContextAsync();
var nullSchedule = await nullApi.GetScheduleAsync(3, 10, new DateOnly(2026, 12, 2), new DateOnly(2026, 12, 8));
Check("api: null timetable/subjects tolerated", nullContext.EduGroups[0].Timetable is null &&
                                                    nullContext.EduGroups[0].Subjects.Count == 0);
Check("api: null maxMarkValue tolerated", nullSchedule.Days[0].Works[0].MaxMarkValue == 0 &&
                                          nullSchedule.Days[0].Works[0].IsImportant == false);

// --- Auth: redirect с access_token во фрагменте ---
var authHandler = new FakeHandler(request =>
{
    if (request.Method == HttpMethod.Get && request.RequestUri!.AbsolutePath == "/login/")
        return Html("<html><div class=\"login__body__captcha login__body__captcha_hidden\"></div></html>");

    if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath == "/login/")
    {
        var response = new HttpResponseMessage(HttpStatusCode.Redirect);
        response.Headers.Location = new Uri("https://login.dnevnik.ru/oauth2?response_type=token&client_id=test");
        return response;
    }

    if (request.RequestUri!.AbsolutePath.StartsWith("/oauth2"))
    {
        var response = new HttpResponseMessage(HttpStatusCode.Redirect);
        response.Headers.Location = new Uri("https://login.dnevnik.ru/done#access_token=token-xyz&expires_in=7200");
        return response;
    }

    return Html("unexpected");
});

using var auth = new DnevnikAuthService("test-client", authHandler);
var session = await auth.LoginAsync("student", "password");
Check("auth: token extracted", session.AccessToken == "token-xyz" && session.ExpiresIn == 7200);
Check("auth: session hides token", !session.ToString().Contains("token-xyz"));
Check("auth: post has form", authHandler.Requests.Any(r =>
    r.Method == HttpMethod.Post &&
    r.Content is FormUrlEncodedContent));

// --- Auth: неверный пароль ---
var badAuthHandler = new FakeHandler(request =>
{
    if (request.Method == HttpMethod.Get)
        return Html("<html><div class=\"login__body__captcha login__body__captcha_hidden\"></div></html>");
    return Html(errorHtml);
});
using var badAuth = new DnevnikAuthService("test-client", badAuthHandler);
try
{
    await badAuth.LoginAsync("student", "wrong");
    Check("auth: bad password throws", false);
}
catch (DnevnikAuthException exception)
{
    Check("auth: bad password throws", exception.Message == "Неверный логин или пароль.");
}

// --- API client: redirect не должен уводить Access-Token на другой origin ---
var redirectApiHandler = new FakeHandler(request =>
{
    if (request.RequestUri!.AbsolutePath.EndsWith("/users/me"))
    {
        var response = new HttpResponseMessage(HttpStatusCode.Redirect);
        response.Headers.Location = new Uri("https://evil.example/collect");
        return response;
    }

    return Json("""{"id":1,"personId":2}""");
});
using var apiRedirect = new DnevnikApiClient(new HttpClient(redirectApiHandler)
{
    BaseAddress = new Uri("https://api.dnevnik.ru/v2/")
});
apiRedirect.SetAccessToken("secret-token");
try
{
    await apiRedirect.GetMeAsync();
    Check("api: redirect stopped", false);
}
catch (DnevnikApiException exception)
{
    Check("api: redirect stopped", exception.StatusCode == HttpStatusCode.Redirect &&
                                       redirectApiHandler.Requests.Count == 1);
}

// --- Auth: редирект на чужой хост запрещён ---
var foreignRedirectHandler = new FakeHandler(request =>
{
    if (request.Method == HttpMethod.Get && request.RequestUri!.AbsolutePath == "/login/")
        return Html("<html><div class=\"login__body__captcha login__body__captcha_hidden\"></div></html>");

    var response = new HttpResponseMessage(HttpStatusCode.Redirect);
    response.Headers.Location = new Uri("https://evil.example/#access_token=stolen");
    return response;
});
using var foreignAuth = new DnevnikAuthService("test-client", foreignRedirectHandler);
try
{
    await foreignAuth.LoginAsync("student", "password");
    Check("auth: foreign redirect rejected", false);
}
catch (DnevnikAuthException)
{
    Check("auth: foreign redirect rejected",
        foreignRedirectHandler.Requests.All(request => request.RequestUri!.Host == "login.dnevnik.ru"));
}

// --- Auth: http-редирект запрещён ---
var httpRedirectHandler = new FakeHandler(request =>
{
    if (request.Method == HttpMethod.Get && request.RequestUri!.AbsolutePath == "/login/")
        return Html("<html><div class=\"login__body__captcha login__body__captcha_hidden\"></div></html>");

    var response = new HttpResponseMessage(HttpStatusCode.Redirect);
    response.Headers.Location = new Uri("http://login.dnevnik.ru/#access_token=stolen");
    return response;
});
using var httpAuth = new DnevnikAuthService("test-client", httpRedirectHandler);
try
{
    await httpAuth.LoginAsync("student", "password");
    Check("auth: http redirect rejected", false);
}
catch (DnevnikAuthException)
{
    Check("auth: http redirect rejected", true);
}

// --- Auth: нет интернета — понятная ошибка, не generic ---
using var offlineAuth = new DnevnikAuthService("test-client", new ThrowingHandler(new HttpRequestException("offline")));
try
{
    await offlineAuth.LoginAsync("student", "password");
    Check("auth: offline message", false);
}
catch (DnevnikAuthException exception)
{
    Check("auth: offline message", exception.Message.Contains("интернет", StringComparison.OrdinalIgnoreCase));
}

// --- Auth: капча без картинки не роняет приложение ---
var captchaAuthHandler = new FakeHandler(request =>
{
    if (request.Method == HttpMethod.Get && request.RequestUri!.AbsolutePath == "/login/")
        return Html(captchaHtml);
    return new HttpResponseMessage(HttpStatusCode.InternalServerError);
});
using var captchaAuth = new DnevnikAuthService("test-client", captchaAuthHandler);
try
{
    await captchaAuth.LoginAsync("student", "password");
    Check("auth: captcha throws", false);
}
catch (CaptchaRequiredException exception)
{
    Check("auth: captcha throws", exception.CaptchaId == "id-abc" && exception.ImageBytes is null);
}

Console.WriteLine();
Console.WriteLine($"Итого: {passed} passed, {failures.Count} failed");
if (failures.Count > 0)
{
    Console.WriteLine("Провалено: " + string.Join(", ", failures));
    return 1;
}

return 0;

static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK)
{
    Content = new StringContent(body, Encoding.UTF8, "application/json")
};

static HttpResponseMessage Html(string body) => new(HttpStatusCode.OK)
{
    Content = new StringContent(body, Encoding.UTF8, "text/html")
};

internal sealed class ThrowingHandler : HttpMessageHandler
{
    private readonly Exception _exception;

    public ThrowingHandler(Exception exception) => _exception = exception;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromException<HttpResponseMessage>(_exception);
}

internal sealed class FakeHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

    public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

    public List<HttpRequestMessage> Requests { get; } = [];
    public HttpRequestMessage? LastRequest { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        LastRequest = request;
        Requests.Add(request);
        var response = _responder(request);
        response.RequestMessage = request;
        return Task.FromResult(response);
    }
}
