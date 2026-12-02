using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using DnevnikDesktop.Core.Models;

namespace DnevnikDesktop.Core;

/// <summary>
/// Тонкий клиент официального REST API. Токен передаётся только в заголовке
/// Access-Token, не попадает в URL и не логируется.
/// </summary>
public sealed class DnevnikApiClient : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true,
            NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString
        };
        options.Converters.Add(new TolerantInt32Converter());
        options.Converters.Add(new TolerantNullableInt32Converter());
        options.Converters.Add(new TolerantInt64Converter());
        options.Converters.Add(new TolerantNullableInt64Converter());
        options.Converters.Add(new TolerantBooleanConverter());
        options.Converters.Add(new TolerantNullableBooleanConverter());
        return options;
    }

    private readonly HttpClient _http;
    private readonly bool _ownsHttpClient;

    public DnevnikApiClient(HttpClient? httpClient = null)
    {
        if (httpClient is null)
        {
            var handler = new HttpClientHandler
            {
                AllowAutoRedirect = false,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate |
                                         DecompressionMethods.Brotli
            };
            _http = new HttpClient(handler)
            {
                BaseAddress = new Uri(DnevnikDefaults.ApiBaseUrl),
                Timeout = TimeSpan.FromSeconds(35)
            };
            _http.DefaultRequestHeaders.UserAgent.ParseAdd(DnevnikDefaults.UserAgent);
            _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            _ownsHttpClient = true;
        }
        else
        {
            _http = httpClient;
            _ownsHttpClient = false;
        }
    }

    public string? AccessToken { get; private set; }

    public bool IsAuthenticated => !string.IsNullOrWhiteSpace(AccessToken);

    public void SetAccessToken(string? token)
    {
        AccessToken = string.IsNullOrWhiteSpace(token) ? null : token.Trim();
    }

    public Task<UserProfile> GetMeAsync(CancellationToken cancellationToken = default) =>
        GetAsync<UserProfile>("users/me", cancellationToken);

    public Task<ContextInfo> GetContextAsync(CancellationToken cancellationToken = default) =>
        GetAsync<ContextInfo>("users/me/context", cancellationToken);

    public async Task<IReadOnlyList<long>> GetChildrenAsync(CancellationToken cancellationToken = default) =>
        await GetAsync<List<long>>("users/me/children", cancellationToken).ConfigureAwait(false) ?? [];

    public Task<Person> GetPersonAsync(long personId, CancellationToken cancellationToken = default) =>
        GetAsync<Person>($"persons/{Long(personId)}", cancellationToken);

    public async Task<IReadOnlyList<EduGroup>> GetPersonEduGroupsAsync(
        long personId,
        CancellationToken cancellationToken = default) =>
        await GetAsync<List<EduGroup>>($"persons/{Long(personId)}/edu-groups", cancellationToken)
            .ConfigureAwait(false) ?? [];

    public Task<EduGroup> GetEduGroupAsync(long groupId, CancellationToken cancellationToken = default) =>
        GetAsync<EduGroup>($"edu-groups/{Long(groupId)}", cancellationToken);

    public async Task<IReadOnlyList<Subject>> GetGroupSubjectsAsync(
        long groupId,
        CancellationToken cancellationToken = default) =>
        await GetAsync<List<Subject>>($"edu-groups/{Long(groupId)}/subjects", cancellationToken)
            .ConfigureAwait(false) ?? [];

    public async Task<IReadOnlyList<ReportingPeriod>> GetReportingPeriodsAsync(
        long groupId,
        CancellationToken cancellationToken = default) =>
        await GetAsync<List<ReportingPeriod>>($"edu-groups/{Long(groupId)}/reporting-periods", cancellationToken)
            .ConfigureAwait(false) ?? [];

    public Task<ScheduleResponse> GetScheduleAsync(
        long personId,
        long groupId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default) =>
        GetAsync<ScheduleResponse>(
            $"persons/{Long(personId)}/groups/{Long(groupId)}/schedules",
            cancellationToken,
            ("startDate", Date(from)),
            ("endDate", Date(to)));

    public Task<HomeworksResponse> GetHomeworksAsync(
        long personId,
        long schoolId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default) =>
        GetAsync<HomeworksResponse>(
            $"persons/{Long(personId)}/school/{Long(schoolId)}/homeworks",
            cancellationToken,
            ("startDate", Date(from)),
            ("endDate", Date(to)));

    public async Task<IReadOnlyList<Mark>> GetMarksAsync(
        long personId,
        long groupId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default) =>
        await GetAsync<List<Mark>>(
                $"persons/{Long(personId)}/edu-groups/{Long(groupId)}/marks/{Date(from)}/{Date(to)}",
                cancellationToken)
            .ConfigureAwait(false) ?? [];

    public async Task<IReadOnlyList<SubjectFinalMark>> GetFinalMarksAsync(
        long personId,
        long groupId,
        CancellationToken cancellationToken = default) =>
        await GetAsync<List<SubjectFinalMark>>(
                $"persons/{Long(personId)}/edu-groups/{Long(groupId)}/final-marks",
                cancellationToken)
            .ConfigureAwait(false) ?? [];

    public async Task<string?> GetAvgMarkAsync(
        long personId,
        long periodId,
        long? subjectId = null,
        CancellationToken cancellationToken = default)
    {
        var path = $"persons/{Long(personId)}/reporting-periods/{Long(periodId)}/avg-mark";
        if (subjectId is not null)
            path = $"persons/{Long(personId)}/reporting-periods/{Long(periodId)}/subjects/{Long(subjectId.Value)}/avg-mark";

        var element = await GetAsync<JsonElement>(path, cancellationToken).ConfigureAwait(false);
        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.GetRawText(),
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            _ => null
        };
    }

    public Task<LessonLogResponse> GetLessonLogAsync(
        long personId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default) =>
        GetAsync<LessonLogResponse>(
            $"persons/{Long(personId)}/lesson-log-entries",
            cancellationToken,
            ("startDate", Date(from)),
            ("endDate", Date(to)));

    public async Task<Timetable?> GetTimetableAsync(
        long groupId,
        CancellationToken cancellationToken = default)
    {
        var element = await GetAsync<JsonElement>($"edu-groups/{Long(groupId)}/timetables", cancellationToken)
            .ConfigureAwait(false);

        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                var timetable = item.Deserialize<Timetable>(JsonOptions);
                if (timetable is not null && timetable.Items.Count > 0)
                    return timetable;
            }

            return null;
        }

        return element.Deserialize<Timetable>(JsonOptions);
    }

    public Task<Work> GetWorkAsync(long workId, CancellationToken cancellationToken = default) =>
        GetAsync<Work>($"works/{Long(workId)}", cancellationToken);

    public async Task<IReadOnlyList<Subject>> GetSchoolSubjectsAsync(
        long schoolId,
        CancellationToken cancellationToken = default) =>
        await GetAsync<List<Subject>>($"schools/{Long(schoolId)}/subjects", cancellationToken)
            .ConfigureAwait(false) ?? [];

    public async Task<IReadOnlyList<Person>> GetSchoolTeachersAsync(
        long schoolId,
        CancellationToken cancellationToken = default) =>
        await GetAsync<List<Person>>($"schools/{Long(schoolId)}/teachers", cancellationToken)
            .ConfigureAwait(false) ?? [];

    private async Task<T> GetAsync<T>(
        string path,
        CancellationToken cancellationToken,
        params (string Key, string? Value)[] query)
    {
        if (string.IsNullOrWhiteSpace(AccessToken))
            throw new DnevnikAuthException("Нет токена доступа. Войдите в Дневник.ру.");

        var uri = BuildUri(path, query);
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.TryAddWithoutValidation("Access-Token", AccessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new DnevnikApiException("Сервер Дневник.ру не ответил вовремя. Попробуйте ещё раз.");
        }
        catch (HttpRequestException exception)
        {
            throw new DnevnikApiException(
                "Не удалось подключиться к api.dnevnik.ru. Проверьте интернет и доступность сервиса.",
                innerException: exception);
        }

        using (response)
        {
            if ((int)response.StatusCode is >= 300 and < 400)
            {
                // Не следуем редиректам API: кастомный Access-Token не должен
                // уходить на другой origin. Все методы API — HTTPS и без редиректов.
                throw new DnevnikApiException(
                    "Сервер API вернул перенаправление. Запрос остановлен.",
                    response.StatusCode);
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var correlationId = response.Headers.TryGetValues("X-Correlation-Id", out var values)
                ? values.FirstOrDefault()
                : null;

            if (!response.IsSuccessStatusCode)
                throw BuildApiException(response.StatusCode, body, correlationId);

            if (string.IsNullOrWhiteSpace(body))
                throw new DnevnikApiException("Сервер вернул пустой ответ.", response.StatusCode, correlationId: correlationId);

            try
            {
                var result = JsonSerializer.Deserialize<T>(body, JsonOptions);
                if (result is null)
                    throw new DnevnikApiException("Сервер вернул пустой ответ.", response.StatusCode, correlationId: correlationId);
                return result;
            }
            catch (JsonException exception)
            {
                throw new DnevnikApiException(
                    "Сервер вернул ответ в неожиданном формате.",
                    response.StatusCode,
                    correlationId: correlationId,
                    innerException: exception);
            }
        }
    }

    private static DnevnikApiException BuildApiException(
        HttpStatusCode statusCode,
        string body,
        string? correlationId)
    {
        ApiError? error = null;
        if (!string.IsNullOrWhiteSpace(body))
        {
            try
            {
                error = JsonSerializer.Deserialize<ApiError>(body, JsonOptions);
            }
            catch (JsonException)
            {
                // Текст ошибки ниже будет общим, без HTML и секретов.
            }
        }

        var message = statusCode switch
        {
            HttpStatusCode.Unauthorized =>
                "Сессия истекла или токен недействителен. Войдите в Дневник.ру заново.",
            HttpStatusCode.Forbidden =>
                "Недостаточно прав доступа. Приложению нужны права CommonInfo, FriendsAndRelatives и EducationalInfo.",
            HttpStatusCode.NotFound =>
                "Запрошенные данные не найдены. Возможно, они удалены или недоступны для этой учётной записи.",
            HttpStatusCode.TooManyRequests =>
                "Превышен лимит запросов к API. Подождите несколько минут и повторите.",
            >= HttpStatusCode.InternalServerError =>
                "Сервер Дневник.ру временно недоступен. Попробуйте позже.",
            _ => "Не удалось получить данные из Дневник.ру."
        };

        if (!string.IsNullOrWhiteSpace(error?.Description) && statusCode != HttpStatusCode.Unauthorized)
            message = $"{message} {error.Description.Trim()}";

        return new DnevnikApiException(message.Trim(), statusCode, error?.Type, correlationId);
    }

    private static Uri BuildUri(string path, params (string Key, string? Value)[] query)
    {
        var url = DnevnikDefaults.ApiBaseUrl + path.TrimStart('/');
        if (query.Length == 0)
            return new Uri(url, UriKind.Absolute);

        var parts = query
            .Where(pair => !string.IsNullOrWhiteSpace(pair.Value))
            .Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value!)}");
        return new Uri(url + "?" + string.Join("&", parts), UriKind.Absolute);
    }

    private static string Long(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Date(DateOnly value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public void Dispose()
    {
        if (_ownsHttpClient)
            _http.Dispose();
    }
}
