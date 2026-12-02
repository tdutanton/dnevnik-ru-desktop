using System.Text.Json.Serialization;

namespace DnevnikDesktop.Core.Models;

// Модели повторяют только те поля официального API dnevnik.ru, которые нужны приложению.
// Все неизвестные поля игнорируются: API может расширять ответы без предупреждения.

public sealed class UserProfile
{
    public long Id { get; set; }
    public long PersonId { get; set; }
    public string? Login { get; set; }
    public string? FullName { get; set; }
    public string? ShortName { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? MiddleName { get; set; }
    public string? Timezone { get; set; }
    public List<string> Roles { get; set; } = [];

    [JsonIgnore]
    public string DisplayName => FirstNonEmpty(FullName, ShortName, Login, $"Пользователь {Id}");

    private static string FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? string.Empty;
}

public sealed class ContextInfo
{
    public long UserId { get; set; }
    public long PersonId { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? MiddleName { get; set; }
    public string? ShortName { get; set; }
    public List<string> Roles { get; set; } = [];
    public List<ContextPerson> Children { get; set; } = [];
    public List<ContextSchool> Schools { get; set; } = [];
    public List<EduGroup> EduGroups { get; set; } = [];
    public List<long> SchoolIds { get; set; } = [];
    public List<long> GroupIds { get; set; } = [];

    [JsonIgnore]
    public string DisplayName
    {
        get
        {
            var parts = new[] { LastName, FirstName, MiddleName }
                .Where(p => !string.IsNullOrWhiteSpace(p));
            var result = string.Join(' ', parts);
            return string.IsNullOrWhiteSpace(result)
                ? FirstNonEmpty(ShortName, $"Пользователь {UserId}")
                : result;
        }
    }

    private static string FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? string.Empty;
}

public sealed class ContextPerson
{
    public long PersonId { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? MiddleName { get; set; }
    public string? ShortName { get; set; }
    public List<long> SchoolIds { get; set; } = [];
    public List<long> GroupIds { get; set; } = [];
    public string? AvatarUrl { get; set; }

    [JsonIgnore]
    public string DisplayName
    {
        get
        {
            var parts = new[] { LastName, FirstName, MiddleName }
                .Where(p => !string.IsNullOrWhiteSpace(p));
            var result = string.Join(' ', parts);
            return string.IsNullOrWhiteSpace(result)
                ? FirstNonEmpty(ShortName, $"Ученик {PersonId}")
                : result;
        }
    }

    private static string FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? string.Empty;
}

public sealed class ContextSchool
{
    public long Id { get; set; }
    public string? Name { get; set; }
    public string? Type { get; set; }
    public List<long> GroupIds { get; set; } = [];
}

public sealed class EduGroup
{
    public long Id { get; set; }

    [JsonPropertyName("schoolID")]
    public long SchoolId { get; set; }

    public List<long> ParentIds { get; set; } = [];
    public string? Type { get; set; }
    public string? Name { get; set; }
    public string? FullName { get; set; }
    public int Parallel { get; set; }
    public long? Timetable { get; set; }
    public string? Status { get; set; }
    public int StudyYear { get; set; }
    public string? EducationType { get; set; }

    private List<Subject> _subjects = [];
    public List<Subject> Subjects
    {
        get => _subjects;
        set => _subjects = value ?? [];
    }

    public string? JournalType { get; set; }

    [JsonIgnore]
    public string DisplayName => FirstNonEmpty(FullName, Name, $"Класс {Id}");

    [JsonIgnore]
    public bool IsActive => string.Equals(Status, "Active", StringComparison.OrdinalIgnoreCase);

    private static string FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? string.Empty;
}

public sealed class Subject
{
    public long Id { get; set; }
    public string? Name { get; set; }
    public string? KnowledgeArea { get; set; }
    public int KnowledgeAreaId { get; set; }
    public bool HalfYear { get; set; }

    [JsonIgnore]
    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? $"Предмет {Id}" : Name.Trim();
}

public sealed class ReportingPeriod
{
    public long Id { get; set; }
    public DateTime? Start { get; set; }
    public DateTime? Finish { get; set; }
    public int Number { get; set; }
    public string? Type { get; set; }
    public string? Name { get; set; }
    public int Year { get; set; }

    [JsonIgnore]
    public string DisplayName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Name))
                return Name.Trim();

            return Start is not null && Finish is not null
                ? $"{Start:dd.MM.yyyy} — {Finish:dd.MM.yyyy}"
                : $"Период {Number + 1}";
        }
    }
}

public sealed class ScheduleResponse
{
    public List<ScheduleDay> Days { get; set; } = [];
}

public sealed class ScheduleDay
{
    public DateTime? Date { get; set; }
    public List<Lesson> Lessons { get; set; } = [];
    public List<Mark> Marks { get; set; } = [];
    public List<Work> Works { get; set; } = [];
    public List<Work> Homeworks { get; set; } = [];
    public List<PlainSubject> Subjects { get; set; } = [];
    public List<EduWorkType> WorkTypes { get; set; } = [];
    public List<LessonLogEntry> LessonLogEntries { get; set; } = [];
    public List<LessonTeacher> Teachers { get; set; } = [];
    public DateTime? NextDate { get; set; }
}

public sealed class Lesson
{
    public long Id { get; set; }
    public string? Title { get; set; }
    public DateTime? Date { get; set; }
    public int Number { get; set; }
    public long SubjectId { get; set; }
    public string? Status { get; set; }
    public long ResultPlaceId { get; set; }
    public string? Building { get; set; }
    public string? Place { get; set; }
    public string? Floor { get; set; }
    public string? Hours { get; set; }
    public List<long> Works { get; set; } = [];
    public List<long> Teachers { get; set; } = [];

    [JsonIgnore]
    public bool IsCancelled => string.Equals(Status, "Cancelled", StringComparison.OrdinalIgnoreCase);
}

public sealed class Work
{
    public long Id { get; set; }
    public string? Type { get; set; }
    public long WorkType { get; set; }
    public string? MarkType { get; set; }
    public int MarkCount { get; set; }
    public long Lesson { get; set; }
    public bool DisplayInJournal { get; set; }
    public string? Status { get; set; }
    public long EduGroup { get; set; }
    public List<TaskItem> Tasks { get; set; } = [];
    public string? Text { get; set; }
    public int PeriodNumber { get; set; }
    public string? PeriodType { get; set; }
    public long SubjectId { get; set; }
    public bool IsImportant { get; set; }
    public DateTime? TargetDate { get; set; }
    public DateTime? SentDate { get; set; }
    public long CreatedBy { get; set; }
    public List<long> Files { get; set; } = [];
    public int MaxMarkValue { get; set; }
}

public sealed class TaskItem
{
    public long Id { get; set; }
    public long Person { get; set; }
    public long Work { get; set; }
    public string? Status { get; set; }
    public DateTime? TargetDate { get; set; }
}

public sealed class Mark
{
    public long Id { get; set; }
    public string? Type { get; set; }
    public string? Value { get; set; }
    public string? TextValue { get; set; }
    public long Person { get; set; }
    public long Work { get; set; }
    public long Lesson { get; set; }
    public int Number { get; set; }
    public DateTime? Date { get; set; }
    public long WorkType { get; set; }
    public string? Mood { get; set; }

    [JsonPropertyName("use_avg_calc")]
    public bool UseAvgCalc { get; set; } = true;

    [JsonIgnore]
    public string DisplayValue => string.IsNullOrWhiteSpace(TextValue) ? Value ?? "—" : TextValue.Trim();
}

public sealed class HomeworksResponse
{
    public List<Work> Works { get; set; } = [];
    public List<PlainSubject> Subjects { get; set; } = [];
    public List<PlainLesson> Lessons { get; set; } = [];
    public List<FileAttachment> Files { get; set; } = [];
    public List<Person> Teachers { get; set; } = [];
}

public sealed class PlainLesson
{
    public long Id { get; set; }
    public string? Title { get; set; }
    public DateTime? Date { get; set; }
    public int Number { get; set; }
    public long SubjectId { get; set; }
    public string? Status { get; set; }
    public long ResultPlaceId { get; set; }
    public string? Building { get; set; }
    public string? Place { get; set; }
    public string? Floor { get; set; }
    public string? Hours { get; set; }
    public List<long> Works { get; set; } = [];
    public List<long> Teachers { get; set; } = [];
}

public sealed class PlainSubject
{
    public long Id { get; set; }
    public string? Name { get; set; }
    public int KnowledgeAreaId { get; set; }
}

public sealed class FileAttachment
{
    public long Id { get; set; }
    public string? Name { get; set; }
    public string? Url { get; set; }
}

public sealed class Person
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? MiddleName { get; set; }
    public string? ShortName { get; set; }

    [JsonIgnore]
    public string DisplayName
    {
        get
        {
            var parts = new[] { LastName, FirstName, MiddleName }
                .Where(p => !string.IsNullOrWhiteSpace(p));
            var result = string.Join(' ', parts);
            return string.IsNullOrWhiteSpace(result)
                ? FirstNonEmpty(ShortName, $"Участник {Id}")
                : result;
        }
    }

    private static string FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? string.Empty;
}

public sealed class LessonTeacher
{
    public Person? Person { get; set; }
    public string? Role { get; set; }
}

public sealed class EduWorkType
{
    public long Id { get; set; }
    public long SchoolId { get; set; }
    public string? Abbreviation { get; set; }
    public string? Name { get; set; }
    public bool IsFinal { get; set; }
    public bool IsImportant { get; set; }
    public int KindId { get; set; }
    public string? Kind { get; set; }
}

public sealed class SubjectFinalMark
{
    public long Subject { get; set; }

    [JsonPropertyName("final-mark")]
    public Mark? FinalMark { get; set; }
}

public sealed class LessonLogResponse
{
    public List<LessonLogEntry> LogEntries { get; set; } = [];
    public List<Lesson> Lessons { get; set; } = [];
}

public sealed class LessonLogEntry
{
    public long Person { get; set; }
    public long Lesson { get; set; }
    public string? Comment { get; set; }
    public string? Status { get; set; }
    public DateTime? CreatedDate { get; set; }
}

public sealed class Timetable
{
    public string? Name { get; set; }
    public DateTime? Start { get; set; }
    public int FirstLessonNumber { get; set; }
    public List<TimetableItem> Items { get; set; } = [];
}

public sealed class TimetableItem
{
    public long Id { get; set; }
    public DateTime? Start { get; set; }
    public DateTime? Finish { get; set; }
    public string? Name { get; set; }
    public string? Type { get; set; }
    public List<string> DaysOfWeek { get; set; } = [];
    public int LessonNumber { get; set; }
}

public sealed class ApiError
{
    public string? Type { get; set; }
    public string? Description { get; set; }
    public string? Message { get; set; }
}

public sealed class AuthorizationToken
{
    public string? AccessToken { get; set; }
    public long ExpiresIn { get; set; }
    public string? RefreshToken { get; set; }
    public string? Scope { get; set; }
    public long User { get; set; }
}

public sealed class TokenRequest
{
    public string? Code { get; set; }
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
    public string? GrantType { get; set; }
    public string? RefreshToken { get; set; }
}
