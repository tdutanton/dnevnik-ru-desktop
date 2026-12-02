using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using DnevnikDesktop.Core;
using DnevnikDesktop.Core.Models;
using DnevnikDesktop.Services;

namespace DnevnikDesktop.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");
    private static readonly Regex LessonTimeRegex = new(
        @"(?<start>\d{1,2}:\d{2})\s*[-–—]\s*(?<end>\d{1,2}:\d{2})",
        RegexOptions.Compiled);
    private static readonly string[] MonthNamesGenitive =
    [
        "января", "февраля", "марта", "апреля", "мая", "июня",
        "июля", "августа", "сентября", "октября", "ноября", "декабря"
    ];

    private readonly DnevnikApiClient _api;
    private readonly ITokenStore _tokenStore;
    private readonly SettingsStore _settingsStore;
    private readonly Dictionary<long, IReadOnlyList<Person>> _schoolTeachersCache = [];
    private DnevnikAuthService _auth;
    private AppSettings _settings = new();
    private ContextInfo? _context;
    private UserProfile? _profile;
    private ChildOption? _selectedChild;
    private GroupOption? _selectedGroup;
    private PeriodOption? _selectedPeriod;
    private long _schoolId;
    private DateTime _weekStart = StartOfWeek(DateTime.Today);
    private int _busyDepth;
    private bool _isAuthenticated;
    private bool _isBusy;
    private bool _rememberToken;
    private bool _isTokenPanelVisible;
    private string _busyText = "";
    private string _errorMessage = "";
    private string _statusMessage = "";
    private string _login = "";
    private string _userDisplayName = "";
    private string _roleLabel = "";
    private string _schoolName = "";
    private string _classLabel = "";
    private string _sectionSubtitle = "";
    private string _scheduleSubtitle = "";
    private string _homeworkSubtitle = "";
    private string _marksSubtitle = "";
    private string _performanceSubtitle = "";
    private string _lastUpdatedLabel = "";
    private string _marksSummary = "";
    private string _performanceAverage = "—";
    private string _performanceMarksCount = "0";
    private string _performanceFinalCount = "0";
    private string _performanceMissed = "0";
    private string _attendanceSummary = "";
    private bool _hasSchedule;
    private bool _hasHomeworks;
    private bool _hasMarks;
    private bool _hasPerformance;
    private AppSection _selectedSection = AppSection.Schedule;
    private NavItem? _selectedNavigation;

    public MainViewModel()
        : this(new DnevnikApiClient(), new DnevnikAuthService(), new WindowsCredentialTokenStore(), new SettingsStore())
    {
    }

    public MainViewModel(
        DnevnikApiClient api,
        DnevnikAuthService auth,
        ITokenStore tokenStore,
        SettingsStore settingsStore)
    {
        _api = api;
        _auth = auth;
        _tokenStore = tokenStore;
        _settingsStore = settingsStore;

        Navigation =
        [
            new NavItem(AppSection.Schedule, "Расписание"),
            new NavItem(AppSection.Homework, "Домашние задания"),
            new NavItem(AppSection.Marks, "Оценки"),
            new NavItem(AppSection.Performance, "Успеваемость")
        ];
        _selectedNavigation = Navigation[0];

        RefreshCommand = new AsyncRelayCommand(RefreshAsync);
        PreviousWeekCommand = new AsyncRelayCommand(PreviousWeekAsync);
        NextWeekCommand = new AsyncRelayCommand(NextWeekAsync);
        CurrentWeekCommand = new AsyncRelayCommand(CurrentWeekAsync);
        LogoutCommand = new RelayCommand(Logout);
        ClearErrorCommand = new RelayCommand(() => ErrorMessage = "");
        OpenDocsCommand = new RelayCommand(OpenDocumentation);
    }

    public ObservableCollection<NavItem> Navigation { get; }
    public ObservableCollection<ChildOption> Children { get; } = [];
    public ObservableCollection<GroupOption> Groups { get; } = [];
    public ObservableCollection<PeriodOption> Periods { get; } = [];
    public ObservableCollection<ScheduleDayVm> ScheduleDays { get; } = [];
    public ObservableCollection<HomeworkDayVm> HomeworkDays { get; } = [];
    public ObservableCollection<HomeworkVm> Homeworks { get; } = [];
    public ObservableCollection<MarkVm> Marks { get; } = [];
    public ObservableCollection<PerformanceRowVm> PerformanceRows { get; } = [];

    public AsyncRelayCommand RefreshCommand { get; }
    public AsyncRelayCommand PreviousWeekCommand { get; }
    public AsyncRelayCommand NextWeekCommand { get; }
    public AsyncRelayCommand CurrentWeekCommand { get; }
    public RelayCommand LogoutCommand { get; }
    public RelayCommand ClearErrorCommand { get; }
    public RelayCommand OpenDocsCommand { get; }

    public bool IsAuthenticated
    {
        get => _isAuthenticated;
        private set
        {
            if (!SetProperty(ref _isAuthenticated, value))
                return;

            OnPropertyChanged(nameof(IsLoginVisible));
            OnPropertyChanged(nameof(IsShellVisible));
        }
    }

    public bool IsLoginVisible => !IsAuthenticated;
    public bool IsShellVisible => IsAuthenticated;

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
                OnPropertyChanged(nameof(IsNotBusy));
        }
    }

    public bool IsNotBusy => !IsBusy;

    public string BusyText
    {
        get => _busyText;
        private set => SetProperty(ref _busyText, value);
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        set
        {
            if (SetProperty(ref _errorMessage, value ?? ""))
                OnPropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public string StatusMessage
    {
        get => _statusMessage;
        set
        {
            if (SetProperty(ref _statusMessage, value ?? ""))
                OnPropertyChanged(nameof(HasStatus));
        }
    }

    public bool HasStatus => !string.IsNullOrWhiteSpace(StatusMessage);

    public string Login
    {
        get => _login;
        set => SetProperty(ref _login, value?.Trim() ?? "");
    }

    public bool RememberToken
    {
        get => _rememberToken;
        set => SetProperty(ref _rememberToken, value);
    }

    public bool IsTokenPanelVisible
    {
        get => _isTokenPanelVisible;
        set => SetProperty(ref _isTokenPanelVisible, value);
    }

    public ChildOption? SelectedChild
    {
        get => _selectedChild;
        set => SetProperty(ref _selectedChild, value);
    }

    public GroupOption? SelectedGroup
    {
        get => _selectedGroup;
        set => SetProperty(ref _selectedGroup, value);
    }

    public PeriodOption? SelectedPeriod
    {
        get => _selectedPeriod;
        set => SetProperty(ref _selectedPeriod, value);
    }

    public NavItem? SelectedNavigation
    {
        get => _selectedNavigation;
        set => SetProperty(ref _selectedNavigation, value);
    }

    public AppSection SelectedSection
    {
        get => _selectedSection;
        set
        {
            if (!SetProperty(ref _selectedSection, value))
                return;

            OnPropertyChanged(nameof(SectionTitle));
            OnPropertyChanged(nameof(IsWeekSection));
            OnPropertyChanged(nameof(IsPeriodSection));
            SectionSubtitle = CurrentSectionSubtitle;
        }
    }

    public string SectionTitle => SelectedSection switch
    {
        AppSection.Schedule => "Расписание",
        AppSection.Homework => "Домашние задания",
        AppSection.Marks => "Оценки",
        _ => "Успеваемость"
    };

    public bool IsWeekSection => SelectedSection is AppSection.Schedule or AppSection.Homework;
    public bool IsPeriodSection => SelectedSection is AppSection.Marks or AppSection.Performance;

    public string SectionSubtitle
    {
        get => _sectionSubtitle;
        private set => SetProperty(ref _sectionSubtitle, value);
    }

    private string CurrentSectionSubtitle => SelectedSection switch
    {
        AppSection.Schedule => _scheduleSubtitle,
        AppSection.Homework => _homeworkSubtitle,
        AppSection.Marks => _marksSubtitle,
        _ => _performanceSubtitle
    };

    public string UserDisplayName
    {
        get => _userDisplayName;
        private set => SetProperty(ref _userDisplayName, value);
    }

    public string RoleLabel
    {
        get => _roleLabel;
        private set => SetProperty(ref _roleLabel, value);
    }

    public string SchoolName
    {
        get => _schoolName;
        private set => SetProperty(ref _schoolName, value);
    }

    public string ClassLabel
    {
        get => _classLabel;
        private set => SetProperty(ref _classLabel, value);
    }

    public string LastUpdatedLabel
    {
        get => _lastUpdatedLabel;
        private set => SetProperty(ref _lastUpdatedLabel, value);
    }

    public string MarksSummary
    {
        get => _marksSummary;
        private set => SetProperty(ref _marksSummary, value);
    }

    public string PerformanceAverage
    {
        get => _performanceAverage;
        private set => SetProperty(ref _performanceAverage, value);
    }

    public string PerformanceMarksCount
    {
        get => _performanceMarksCount;
        private set => SetProperty(ref _performanceMarksCount, value);
    }

    public string PerformanceFinalCount
    {
        get => _performanceFinalCount;
        private set => SetProperty(ref _performanceFinalCount, value);
    }

    public string PerformanceMissed
    {
        get => _performanceMissed;
        private set => SetProperty(ref _performanceMissed, value);
    }

    public string AttendanceSummary
    {
        get => _attendanceSummary;
        private set => SetProperty(ref _attendanceSummary, value);
    }

    public bool HasSchedule
    {
        get => _hasSchedule;
        private set => SetProperty(ref _hasSchedule, value);
    }

    public bool HasHomeworks
    {
        get => _hasHomeworks;
        private set => SetProperty(ref _hasHomeworks, value);
    }

    public bool HasMarks
    {
        get => _hasMarks;
        private set => SetProperty(ref _hasMarks, value);
    }

    public bool HasPerformance
    {
        get => _hasPerformance;
        private set => SetProperty(ref _hasPerformance, value);
    }

    public string WeekLabel => FormatWeek(_weekStart);
    public bool IsCurrentWeek => _weekStart.Date == StartOfWeek(DateTime.Today).Date;
    public string DataSourceLabel => "api.dnevnik.ru · официальный API";
    public string ClientIdHint => "Публичный client_id можно заменить переменной DNEVNIK_CLIENT_ID";

    public DateTime WeekStart
    {
        get => _weekStart;
        private set
        {
            if (!SetProperty(ref _weekStart, value))
                return;

            OnPropertyChanged(nameof(WeekLabel));
            OnPropertyChanged(nameof(IsCurrentWeek));
        }
    }

    public async Task InitializeAsync()
    {
        _settings = _settingsStore.Load();
        RememberToken = _settings.RememberToken;

        if (!RememberToken)
        {
            TryDeleteToken();
            return;
        }

        string? token;
        try
        {
            token = _tokenStore.Read();
        }
        catch (Exception)
        {
            StatusMessage = "Не удалось прочитать сохранённый токен. Войдите заново.";
            return;
        }

        if (string.IsNullOrWhiteSpace(token))
            return;

        BeginBusy("Проверка сохранённой сессии…");
        try
        {
            await ConnectWithTokenAsync(token, persist: false);
        }
        catch (DnevnikApiException exception) when (exception.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            _api.SetAccessToken(null);
            IsAuthenticated = false;
            ErrorMessage = exception.Message;
            TryDeleteToken();
        }
        catch (Exception exception)
        {
            _api.SetAccessToken(null);
            IsAuthenticated = false;
            StatusMessage = "Не удалось проверить сохранённую сессию. Проверьте интернет и войдите снова.";
            ErrorMessage = ToUserMessage(exception);
        }
        finally
        {
            EndBusy();
        }
    }

    public async Task LoginAsync(string password, string? captchaText = null, string? captchaId = null)
    {
        if (IsBusy)
            return;

        ErrorMessage = "";
        StatusMessage = "";
        BeginBusy("Вход в Дневник.ру…");
        try
        {
            var session = await _auth.LoginAsync(Login, password, captchaText, captchaId);
            await ConnectWithTokenAsync(session.AccessToken, RememberToken);
        }
        catch (CaptchaRequiredException)
        {
            throw;
        }
        catch (Exception exception)
        {
            _api.SetAccessToken(null);
            IsAuthenticated = false;
            ErrorMessage = ToUserMessage(exception);
            if (ErrorMessage.Contains("Госуслуг", StringComparison.OrdinalIgnoreCase))
            {
                IsTokenPanelVisible = true;
                StatusMessage = "Откройте браузер, войдите через Госуслуги и вставьте полученный access_token в поле ниже.";
            }
        }
        finally
        {
            EndBusy();
        }
    }

    public async Task ImportTokenAsync(string? tokenText)
    {
        if (IsBusy)
            return;

        ErrorMessage = "";
        var token = DnevnikAuthService.ExtractToken(tokenText);
        if (string.IsNullOrWhiteSpace(token))
        {
            ErrorMessage = "Не удалось распознать токен. Вставьте access_token или полный URL после входа.";
            return;
        }

        BeginBusy("Проверка токена…");
        try
        {
            await ConnectWithTokenAsync(token, RememberToken);
            IsTokenPanelVisible = false;
        }
        catch (Exception exception)
        {
            _api.SetAccessToken(null);
            IsAuthenticated = false;
            ErrorMessage = ToUserMessage(exception);
        }
        finally
        {
            EndBusy();
        }
    }

    public void OpenBrowserAuth()
    {
        try
        {
            Process.Start(new ProcessStartInfo(_auth.OAuthUri.ToString()) { UseShellExecute = true });
            IsTokenPanelVisible = true;
            StatusMessage = "После входа скопируйте access_token из адресной строки и вставьте его в поле ниже.";
        }
        catch (Exception)
        {
            ErrorMessage = "Не удалось открыть браузер. Откройте вручную: " + _auth.OAuthUri;
        }
    }

    public async Task SelectChildAsync(ChildOption? child)
    {
        if (IsBusy || child is null)
            return;

        BeginBusy("Загрузка данных ученика…");
        try
        {
            await ApplyChildAsync(child);
            await LoadSectionAsync(SelectedSection);
        }
        catch (Exception exception)
        {
            ErrorMessage = ToUserMessage(exception);
        }
        finally
        {
            EndBusy();
        }
    }

    public async Task SelectGroupAsync(GroupOption? group)
    {
        if (IsBusy || group is null)
            return;

        BeginBusy("Загрузка класса…");
        try
        {
            SelectedGroup = group;
            _settings.LastGroupId = group.Id;
            SaveSettings();
            _schoolId = group.SchoolId;
            if (_schoolId == 0 && _selectedChild is not null)
                _schoolId = _selectedChild.SchoolIds.FirstOrDefault();
            if (_schoolId == 0)
                _schoolId = _context?.Schools.FirstOrDefault()?.Id ?? 0;
            SchoolName = ResolveSchoolName(_schoolId);
            ClassLabel = group.DisplayName;
            await LoadPeriodsAsync(group);
            UpdateSubtitles();
            await LoadSectionAsync(SelectedSection);
        }
        catch (Exception exception)
        {
            ErrorMessage = ToUserMessage(exception);
        }
        finally
        {
            EndBusy();
        }
    }

    public async Task SelectPeriodAsync(PeriodOption? period)
    {
        if (IsBusy || period is null)
            return;

        SelectedPeriod = period;
        UpdateSubtitles();

        if (IsPeriodSection)
            await LoadSectionAsync(SelectedSection);
    }

    public async Task NavigateAsync(NavItem? item)
    {
        if (item is null)
            return;

        SelectedNavigation = item;
        SelectedSection = item.Section;

        if (IsAuthenticated && !IsBusy)
            await LoadSectionAsync(item.Section);
    }

    public void Logout()
    {
        _api.SetAccessToken(null);
        var tokenDeleted = TryDeleteToken();
        if (!tokenDeleted)
            RememberToken = false;
        _auth.Dispose();
        _auth = new DnevnikAuthService();
        _context = null;
        _profile = null;
        IsAuthenticated = false;
        ErrorMessage = "";
        StatusMessage = tokenDeleted
            ? ""
            : "Не удалось удалить сохранённый токен. Вход по сохранённой сессии отключён.";
        IsTokenPanelVisible = false;
        Login = "";
        _settings.LastPersonId = null;
        _settings.LastGroupId = null;
        SaveSettings();
        ClearSessionData();
    }

    private async Task ConnectWithTokenAsync(string token, bool persist)
    {
        _api.SetAccessToken(token);
        var profile = await _api.GetMeAsync();
        var context = await _api.GetContextAsync();

        _profile = profile;
        _context = context;
        ApplyIdentity(profile, context);

        var children = await BuildChildrenAsync(context);
        if (children.Count == 0)
            throw new DnevnikAuthException(
                "Не удалось получить данные ученика. Убедитесь, что у учётной записи есть доступ к дневнику.");

        Children.Clear();
        foreach (var child in children)
            Children.Add(child);

        var preferredChild = Children.FirstOrDefault(c => c.PersonId == _settings.LastPersonId) ?? Children[0];
        SelectedChild = preferredChild;
        await ApplyChildAsync(preferredChild);

        IsAuthenticated = true;
        SaveTokenIfNeeded(token, persist);
        await LoadSectionAsync(SelectedSection);
    }

    private void ApplyIdentity(UserProfile profile, ContextInfo context)
    {
        UserDisplayName = profile.DisplayName;
        RoleLabel = BuildRoleLabel(context.Roles);
        _settings.LastPersonId ??= context.PersonId;
    }

    private async Task<List<ChildOption>> BuildChildrenAsync(ContextInfo context)
    {
        var result = new List<ChildOption>();
        foreach (var child in context.Children)
        {
            var fetchedGroups = child.GroupIds.Count > 0
                ? null
                : await _api.GetPersonEduGroupsAsync(child.PersonId);
            var groupIds = child.GroupIds.Count > 0
                ? child.GroupIds
                : fetchedGroups!.Select(group => group.Id).ToList();
            var schoolIds = child.SchoolIds.Count > 0
                ? child.SchoolIds
                : fetchedGroups?.Select(group => group.SchoolId).Where(id => id != 0).Distinct().ToList() ?? [];

            result.Add(new ChildOption
            {
                PersonId = child.PersonId,
                DisplayName = child.DisplayName,
                GroupIds = groupIds,
                SchoolIds = schoolIds
            });
        }

        if (result.Count == 0 && context.Roles.Contains("EduParent", StringComparer.OrdinalIgnoreCase))
        {
            var childIds = await _api.GetChildrenAsync();
            foreach (var childId in childIds.Take(20))
            {
                var person = await _api.GetPersonAsync(childId);
                var personGroups = await _api.GetPersonEduGroupsAsync(childId);
                result.Add(new ChildOption
                {
                    PersonId = childId,
                    DisplayName = person.DisplayName,
                    GroupIds = personGroups.Select(group => group.Id).ToList(),
                    SchoolIds = personGroups.Select(group => group.SchoolId)
                        .Where(id => id != 0)
                        .Distinct()
                        .ToList()
                });
            }
        }

        if (result.Count == 0 && context.PersonId > 0)
        {
            var selfGroups = context.GroupIds.Count > 0
                ? null
                : await _api.GetPersonEduGroupsAsync(context.PersonId);
            var groupIds = context.GroupIds.Count > 0
                ? context.GroupIds
                : selfGroups!.Select(group => group.Id).ToList();
            var schoolIds = context.SchoolIds.Count > 0
                ? context.SchoolIds
                : selfGroups?.Select(group => group.SchoolId).Where(id => id != 0).Distinct().ToList() ?? [];

            result.Add(new ChildOption
            {
                PersonId = context.PersonId,
                DisplayName = context.DisplayName,
                GroupIds = groupIds,
                SchoolIds = schoolIds,
                IsSelf = true
            });
        }

        return result
            .GroupBy(child => child.PersonId)
            .Select(group => group.First())
            .ToList();
    }

    private async Task ApplyChildAsync(ChildOption child)
    {
        SelectedChild = child;
        _settings.LastPersonId = child.PersonId;
        SaveSettings();

        var groups = await BuildGroupOptionsAsync(child);
        if (groups.Count == 0)
            throw new DnevnikAuthException("Для выбранного ученика не найден активный класс.");

        Groups.Clear();
        foreach (var group in groups)
            Groups.Add(group);

        var preferredGroup = groups.FirstOrDefault(group => group.Id == _settings.LastGroupId) ?? groups[0];
        SelectedGroup = preferredGroup;
        _settings.LastGroupId = preferredGroup.Id;
        SaveSettings();

        _schoolId = preferredGroup.SchoolId;
        if (_schoolId == 0)
            _schoolId = child.SchoolIds.FirstOrDefault();
        if (_schoolId == 0)
            _schoolId = _context?.Schools.FirstOrDefault()?.Id ?? 0;

        SchoolName = ResolveSchoolName(_schoolId);
        ClassLabel = preferredGroup.DisplayName;
        WeekStart = StartOfWeek(DateTime.Today);
        await LoadPeriodsAsync(preferredGroup);
        UpdateSubtitles();
    }

    private async Task<List<GroupOption>> BuildGroupOptionsAsync(ChildOption child)
    {
        var knownGroups = _context?.EduGroups
            .GroupBy(group => group.Id)
            .ToDictionary(grouping => grouping.Key, grouping => grouping.First()) ?? [];
        var groups = new List<EduGroup>();

        foreach (var groupId in child.GroupIds)
        {
            if (knownGroups.TryGetValue(groupId, out var known))
            {
                groups.Add(known);
            }
            else
            {
                try
                {
                    groups.Add(await _api.GetEduGroupAsync(groupId));
                }
                catch (DnevnikApiException exception) when (exception.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    // Класс мог быть архивирован; остальные классы всё равно покажем.
                }
            }
        }

        if (groups.Count == 0 && child.IsSelf)
            groups.AddRange(knownGroups.Values);

        var active = groups.Where(group => group.IsActive).ToList();
        if (active.Count > 0)
            groups = active;

        return groups
            .GroupBy(group => group.Id)
            .Select(group => group.First())
            .OrderBy(group => GroupTypePriority(group.Type))
            .ThenByDescending(group => group.StudyYear)
            .ThenBy(group => group.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Select(group => new GroupOption
            {
                Id = group.Id,
                DisplayName = group.DisplayName,
                SchoolId = group.SchoolId,
                Type = group.Type,
                StudyYear = group.StudyYear,
                Subjects = group.Subjects
            })
            .ToList();
    }

    private async Task LoadPeriodsAsync(GroupOption group)
    {
        if (group.Subjects.Count == 0)
        {
            try
            {
                var subjects = await _api.GetGroupSubjectsAsync(group.Id);
                if (subjects.Count > 0)
                {
                    group.Subjects = subjects;
                    ClassLabel = group.DisplayName;
                }
            }
            catch (DnevnikApiException exception) when (
                exception.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                // Предметы необязательны: расписание и оценки можно показать и без справочника.
            }
        }

        IReadOnlyList<ReportingPeriod> reportingPeriods;
        try
        {
            reportingPeriods = await _api.GetReportingPeriodsAsync(group.Id);
        }
        catch (DnevnikApiException exception) when (exception.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            reportingPeriods = [];
        }

        var options = reportingPeriods
            .Select(period => new PeriodOption
            {
                Id = period.Id,
                DisplayName = period.DisplayName,
                Start = period.Start,
                Finish = period.Finish
            })
            .OrderBy(period => period.Start ?? DateTime.MaxValue)
            .ToList();

        if (options.Count == 0)
        {
            options.Add(new PeriodOption
            {
                Id = 0,
                DisplayName = "Текущий период",
                Start = DateTime.Today.AddMonths(-3),
                Finish = DateTime.Today,
                IsFallback = true
            });
        }

        Periods.Clear();
        foreach (var option in options)
            Periods.Add(option);

        var now = DateTime.Today;
        var current = options.FirstOrDefault(period => period.Contains(now))
                      ?? options.LastOrDefault(period => period.Start is not null && period.Start.Value.Date <= now)
                      ?? options[^1];
        SelectedPeriod = current;
    }

    private async Task LoadSectionAsync(AppSection section)
    {
        if (_selectedChild is null || _selectedGroup is null)
            return;

        if (section == AppSection.Homework && _schoolId == 0)
        {
            ErrorMessage = "Не удалось определить школу ученика. Домашние задания недоступны.";
            return;
        }

        ErrorMessage = "";
        BeginBusy(BusyTextFor(section));
        try
        {
            switch (section)
            {
                case AppSection.Schedule:
                    await LoadScheduleAsync();
                    break;
                case AppSection.Homework:
                    await LoadHomeworksAsync();
                    break;
                case AppSection.Marks:
                    await LoadMarksAsync();
                    break;
                case AppSection.Performance:
                    await LoadPerformanceAsync();
                    break;
            }

            LastUpdatedLabel = $"Обновлено: {DateTime.Now:HH:mm}";
            StatusMessage = "";
        }
        catch (DnevnikApiException exception) when (exception.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            _api.SetAccessToken(null);
            TryDeleteToken();
            IsAuthenticated = false;
            ErrorMessage = exception.Message;
        }
        catch (Exception exception)
        {
            ErrorMessage = ToUserMessage(exception);
        }
        finally
        {
            EndBusy();
        }
    }

    private async Task LoadScheduleAsync()
    {
        var child = _selectedChild!;
        var group = _selectedGroup!;
        var from = DateOnly.FromDateTime(_weekStart);
        var to = DateOnly.FromDateTime(_weekStart.AddDays(6));
        var scheduleTask = _api.GetScheduleAsync(child.PersonId, group.Id, from, to);
        var schoolTeachersTask = TryGetSchoolTeachersAsync(_schoolId);
        await Task.WhenAll(scheduleTask, schoolTeachersTask);

        var schedule = await scheduleTask;
        var schoolTeachers = await schoolTeachersTask;

        var subjectMap = BuildSubjectMap(schedule, group);
        var teacherMap = new Dictionary<long, string>();
        foreach (var teacher in schoolTeachers)
            teacherMap[teacher.Id] = FormatTeacherName(teacher);
        foreach (var teacher in schedule.Days
                     .SelectMany(day => day.Teachers)
                     .Where(teacher => teacher.Person is not null))
        {
            teacherMap.TryAdd(teacher.Person!.Id, FormatTeacherName(teacher.Person));
        }

        var days = new List<ScheduleDayVm>();
        for (var offset = 0; offset < 7; offset++)
        {
            var date = _weekStart.AddDays(offset);
            var apiDay = schedule.Days.FirstOrDefault(day => day.Date?.Date == date.Date);
            var day = new ScheduleDayVm
            {
                Date = date,
                Header = FormatDayHeader(date)
            };

            if (apiDay is not null)
            {
                foreach (var lesson in apiDay.Lessons.OrderBy(lesson => lesson.Number))
                {
                    var subject = subjectMap.GetValueOrDefault(lesson.SubjectId, "Предмет не указан");
                    var teachers = lesson.Teachers
                        .Select(id => teacherMap.GetValueOrDefault(id))
                        .Where(name => !string.IsNullOrWhiteSpace(name))
                        .ToArray();
                    var homework = apiDay.Homeworks
                        .Where(item => item.Lesson == lesson.Id)
                        .Select(item => TextSanitizer.ToPlainText(item.Text, 160))
                        .Where(text => !string.IsNullOrWhiteSpace(text))
                        .ToArray();

                    day.Lessons.Add(new LessonVm
                    {
                        Number = lesson.Number,
                        TimeText = string.IsNullOrWhiteSpace(lesson.Hours) ? "—" : lesson.Hours.Trim(),
                        Subject = subject,
                        Teacher = string.Join(", ", teachers),
                        Room = BuildRoom(lesson.Place, lesson.Building),
                        Status = lesson.IsCancelled ? "Отменён" : "",
                        IsCancelled = lesson.IsCancelled,
                        Homework = string.Join(" · ", homework)
                    });
                }
            }

            day.Details = BuildDayDetails(day.Lessons);
            day.NotifyFilled();
            days.Add(day);
        }

        ScheduleDays.Clear();
        foreach (var day in days)
            ScheduleDays.Add(day);

        HasSchedule = days.Any(day => day.HasLessons);
        _scheduleSubtitle = $"{WeekLabel} · {ClassLabel}";
        if (SelectedSection == AppSection.Schedule)
            SectionSubtitle = _scheduleSubtitle;
    }

    private async Task LoadHomeworksAsync()
    {
        var child = _selectedChild!;
        var group = _selectedGroup!;
        var from = DateOnly.FromDateTime(_weekStart);
        var to = DateOnly.FromDateTime(_weekStart.AddDays(6));
        var response = await _api.GetHomeworksAsync(child.PersonId, _schoolId, from, to);
        var works = response.Works ?? [];
        var subjectsSource = response.Subjects ?? [];
        var lessonsSource = response.Lessons ?? [];
        var teachersSource = response.Teachers ?? [];

        var subjects = subjectsSource
            .GroupBy(subject => subject.Id)
            .ToDictionary(grouping => grouping.Key, grouping => grouping.First().Name ?? $"Предмет {grouping.Key}");
        foreach (var subject in group.Subjects)
            subjects.TryAdd(subject.Id, subject.DisplayName);

        var lessons = lessonsSource.ToDictionary(lesson => lesson.Id);
        var teachers = teachersSource.ToDictionary(teacher => teacher.Id, teacher => teacher.DisplayName);

        var items = new List<HomeworkVm>();
        foreach (var work in works)
        {
            lessons.TryGetValue(work.Lesson, out var lesson);
            var date = work.TargetDate ?? lesson?.Date ?? work.SentDate;
            var subjectId = work.SubjectId != 0 ? work.SubjectId : lesson?.SubjectId ?? 0;
            var subject = subjects.GetValueOrDefault(subjectId, "Предмет не указан");
            var teacherNames = lesson?.Teachers
                .Select(id => teachers.GetValueOrDefault(id))
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .ToArray() ?? [];
            if (teacherNames.Length == 0 && teachers.TryGetValue(work.CreatedBy, out var creator))
                teacherNames = [creator];

            var metaParts = new List<string>();
            if (lesson is not null && lesson.Number > 0)
                metaParts.Add($"Урок {lesson.Number}");
            if (teacherNames.Length > 0)
                metaParts.Add(string.Join(", ", teacherNames));
            if (work.Files.Count > 0)
                metaParts.Add($"Файлов: {work.Files.Count}");

            items.Add(new HomeworkVm
            {
                Date = date,
                DateLabel = date is null ? "Дата не указана" : FormatHomeworkDate(date.Value),
                Subject = subject,
                Text = TextSanitizer.ToPlainText(work.Text, 4000) is { Length: > 0 } text ? text : "Без описания",
                Type = HomeworkTypeText(work.Type),
                Teacher = string.Join(", ", teacherNames),
                Status = HomeworkStatusText(work.Status),
                Meta = string.Join(" · ", metaParts),
                IsImportant = work.IsImportant
            });
        }

        var ordered = items
            .OrderBy(item => item.Date ?? DateTime.MaxValue)
            .ThenBy(item => item.Subject, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        Homeworks.Clear();
        foreach (var item in ordered)
            Homeworks.Add(item);

        HomeworkDays.Clear();
        foreach (var dayGroup in ordered
                     .GroupBy(item => item.Date?.Date)
                     .OrderBy(grouping => grouping.Key ?? DateTime.MaxValue))
        {
            var date = dayGroup.Key;
            var day = new HomeworkDayVm
            {
                Date = date,
                Header = date is null ? "Без даты" : FormatDayHeader(date.Value)
            };
            foreach (var item in dayGroup)
                day.Items.Add(item);
            HomeworkDays.Add(day);
        }

        HasHomeworks = HomeworkDays.Count > 0;
        _homeworkSubtitle = $"{WeekLabel} · {ClassLabel}";
        if (SelectedSection == AppSection.Homework)
            SectionSubtitle = _homeworkSubtitle;
    }

    private async Task LoadMarksAsync()
    {
        var child = _selectedChild!;
        var group = _selectedGroup!;
        var period = _selectedPeriod;
        if (period is null)
            return;

        var from = period.From;
        var to = period.To;
        if (from > to)
            (from, to) = (to, from);

        var today = DateOnly.FromDateTime(DateTime.Today);
        var effectiveTo = to > today ? today : to;
        var marks = effectiveTo < from
            ? []
            : await _api.GetMarksAsync(child.PersonId, group.Id, from, effectiveTo);

        var map = await TryBuildScheduleMapAsync(from, effectiveTo);
        var subjectNames = BuildSubjectNames(group, map);

        var items = new List<MarkVm>();
        foreach (var mark in marks)
        {
            var subjectId = map.ResolveSubjectId(mark);
            var subject = subjectNames.GetValueOrDefault(subjectId, "Предмет не определён");
            var workText = map.Works.TryGetValue(mark.Work, out var work)
                ? TextSanitizer.ToPlainText(work.Text, 120)
                : "";

            items.Add(new MarkVm
            {
                Date = mark.Date,
                DateLabel = mark.Date is null ? "—" : mark.Date.Value.ToString("dd.MM.yyyy", Ru),
                Subject = subject,
                Value = mark.DisplayValue,
                Mood = MoodText(mark.Mood),
                Work = workText
            });
        }

        Marks.Clear();
        foreach (var item in items
                     .OrderByDescending(item => item.Date ?? DateTime.MinValue)
                     .ThenBy(item => item.Subject, StringComparer.CurrentCultureIgnoreCase))
        {
            Marks.Add(item);
        }

        var average = ComputeAverage(marks);
        MarksSummary = $"Оценок: {Marks.Count} · средний балл: {FormatAverage(average)}";
        HasMarks = Marks.Count > 0;
        _marksSubtitle = $"{period.DisplayName} · {ClassLabel}";
        if (SelectedSection == AppSection.Marks)
            SectionSubtitle = _marksSubtitle;
    }

    private async Task LoadPerformanceAsync()
    {
        var child = _selectedChild!;
        var group = _selectedGroup!;
        var period = _selectedPeriod;
        if (period is null)
            return;

        var from = period.From;
        var to = period.To;
        if (from > to)
            (from, to) = (to, from);

        var today = DateOnly.FromDateTime(DateTime.Today);
        var effectiveTo = to > today ? today : to;
        var hasPeriodData = from <= today;

        Task<IReadOnlyList<Mark>> marksTask;
        Task<LessonLogResponse> logTask;
        Task<ScheduleMap> mapTask;
        if (hasPeriodData)
        {
            marksTask = _api.GetMarksAsync(child.PersonId, group.Id, from, effectiveTo);
            logTask = TryOptionalAsync(
                () => _api.GetLessonLogAsync(child.PersonId, from, effectiveTo),
                new LessonLogResponse());
            mapTask = TryBuildScheduleMapAsync(from, effectiveTo);
        }
        else
        {
            marksTask = Task.FromResult<IReadOnlyList<Mark>>([]);
            logTask = Task.FromResult(new LessonLogResponse());
            mapTask = Task.FromResult(new ScheduleMap());
        }

        var finalTask = TryOptionalAsync(
            () => _api.GetFinalMarksAsync(child.PersonId, group.Id),
            (IReadOnlyList<SubjectFinalMark>)[]);

        await Task.WhenAll(marksTask, finalTask, logTask, mapTask);

        var marks = await marksTask;
        var finalMarks = await finalTask;
        var log = await logTask;
        var map = await mapTask;
        var subjectNames = BuildSubjectNames(group, map);
        foreach (var finalMark in finalMarks)
            subjectNames.TryAdd(finalMark.Subject, $"Предмет {finalMark.Subject}");

        var finals = finalMarks
            .Where(mark => mark.FinalMark?.Date is { } finalDate &&
                           period.Start is not null &&
                           period.Finish is not null &&
                           finalDate.Date >= period.Start.Value.Date &&
                           finalDate.Date <= period.Finish.Value.Date)
            .GroupBy(mark => mark.Subject)
            .ToDictionary(grouping => grouping.Key, grouping => grouping.First().FinalMark);

        var rows = new List<PerformanceRowVm>();
        foreach (var subject in subjectNames.OrderBy(pair => pair.Value, StringComparer.CurrentCultureIgnoreCase))
        {
            var subjectMarks = marks
                .Where(mark => map.ResolveSubjectId(mark) == subject.Key)
                .OrderBy(mark => mark.Date)
                .ToList();

            var average = ComputeAverage(subjectMarks);
            var finalMark = finals.GetValueOrDefault(subject.Key);
            var preview = string.Join(" · ", subjectMarks
                .TakeLast(6)
                .Select(mark => mark.DisplayValue));

            rows.Add(new PerformanceRowVm
            {
                Subject = subject.Value,
                FinalMark = finalMark?.DisplayValue ?? "—",
                Average = FormatAverage(average),
                MarksCount = subjectMarks.Count,
                LastMarkDate = subjectMarks.LastOrDefault()?.Date?.ToString("dd.MM.yyyy", Ru) ?? "—",
                MarksPreview = preview
            });
        }

        PerformanceRows.Clear();
        foreach (var row in rows)
            PerformanceRows.Add(row);

        var averageAll = ComputeAverage(marks);
        PerformanceAverage = FormatAverage(averageAll);
        PerformanceMarksCount = marks.Count.ToString(Ru);
        PerformanceFinalCount = finals.Values.Count(mark => mark is not null).ToString(Ru);
        HasPerformance = rows.Count > 0 || log.LogEntries.Count > 0;

        var attendance = BuildAttendanceSummary(log.LogEntries);
        PerformanceMissed = attendance.Missed.ToString(Ru);
        AttendanceSummary = attendance.Text;

        _performanceSubtitle = $"{period.DisplayName} · {ClassLabel}";
        if (SelectedSection == AppSection.Performance)
            SectionSubtitle = _performanceSubtitle;
    }

    private static async Task<T> TryOptionalAsync<T>(Func<Task<T>> load, T fallback)
    {
        try
        {
            return await load();
        }
        catch (DnevnikApiException exception) when (
            exception.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.BadRequest)
        {
            return fallback;
        }
    }

    private async Task<ScheduleMap> TryBuildScheduleMapAsync(DateOnly from, DateOnly to)
    {
        if (from > to || _selectedChild is null || _selectedGroup is null)
            return new ScheduleMap();

        try
        {
            var schedule = await _api.GetScheduleAsync(_selectedChild.PersonId, _selectedGroup.Id, from, to);
            var map = new ScheduleMap();
            foreach (var day in schedule.Days)
            {
                foreach (var subject in day.Subjects)
                    map.Subjects.TryAdd(subject.Id, subject.Name ?? $"Предмет {subject.Id}");

                foreach (var lesson in day.Lessons)
                {
                    if (lesson.SubjectId != 0)
                        map.LessonSubjects[lesson.Id] = lesson.SubjectId;

                    foreach (var work in day.Works.Concat(day.Homeworks))
                    {
                        map.Works[work.Id] = work;
                        var subjectId = work.SubjectId != 0 ? work.SubjectId : lesson.SubjectId;
                        if (subjectId != 0)
                            map.WorkSubjects[work.Id] = subjectId;
                    }
                }
            }

            return map;
        }
        catch (DnevnikApiException exception) when (
            exception.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.BadRequest)
        {
            return new ScheduleMap();
        }
    }

    private static Dictionary<long, string> BuildSubjectMap(ScheduleResponse schedule, GroupOption group)
    {
        var subjects = group.Subjects
            .GroupBy(subject => subject.Id)
            .ToDictionary(grouping => grouping.Key, grouping => grouping.First().DisplayName);

        foreach (var subject in schedule.Days.SelectMany(day => day.Subjects))
            subjects.TryAdd(subject.Id, subject.Name ?? $"Предмет {subject.Id}");

        return subjects;
    }

    private static Dictionary<long, string> BuildSubjectNames(GroupOption group, ScheduleMap map)
    {
        var subjects = group.Subjects
            .GroupBy(subject => subject.Id)
            .ToDictionary(grouping => grouping.Key, grouping => grouping.First().DisplayName);

        foreach (var subject in map.Subjects)
            subjects.TryAdd(subject.Key, subject.Value);

        return subjects;
    }

    private static AttendanceInfo BuildAttendanceSummary(IEnumerable<LessonLogEntry> entries)
    {
        var ill = 0;
        var respectful = 0;
        var absent = 0;
        var late = 0;
        var other = 0;

        foreach (var entry in entries)
        {
            switch (entry.Status?.Trim().ToLowerInvariant())
            {
                case "ill":
                case "sick":
                    ill++;
                    break;
                case "respectful":
                case "valid":
                case "excused":
                case "pass":
                    respectful++;
                    break;
                case "absent":
                case "unexcused":
                case "skip":
                case "truancy":
                    absent++;
                    break;
                case "late":
                    late++;
                    break;
                case null:
                case "":
                case "present":
                case "attended":
                case "attend":
                    break;
                default:
                    other++;
                    break;
            }
        }

        var missed = ill + respectful + absent;
        if (ill + respectful + absent + late + other == 0)
            return new AttendanceInfo(0, "Отметок о пропусках за период нет.");

        var parts = new List<string>
        {
            $"Пропущено: {missed}",
            $"по болезни: {ill}",
            $"уважительная: {respectful}",
            $"без уважительной: {absent}"
        };
        if (late > 0)
            parts.Add($"опозданий: {late}");
        if (other > 0)
            parts.Add($"прочие отметки: {other}");

        return new AttendanceInfo(missed, string.Join(" · ", parts) + ".");
    }

    private static bool TryGetNumericMark(string? value, out double result)
    {
        result = 0;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var match = Regex.Match(value, @"^\s*(\d+(?:[.,]\d+)?)");
        if (!match.Success)
            return false;

        return double.TryParse(
            match.Groups[1].Value.Replace(',', '.'),
            NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out result);
    }

    private static double? ComputeAverage(IEnumerable<Mark> marks)
    {
        var values = marks
            .Where(mark => mark.UseAvgCalc)
            .Select(mark => TryGetNumericMark(mark.Value, out var value) ? value : (double?)null)
            .Where(value => value is not null)
            .Select(value => value!.Value)
            .ToList();

        return values.Count == 0 ? null : values.Average();
    }

    private static string FormatAverage(double? value) =>
        value is null ? "—" : value.Value.ToString("0.00", Ru);


    private static string MoodText(string? mood) => mood?.Trim() switch
    {
        "Good" => "хорошо",
        "Average" => "средне",
        "Bad" => "плохо",
        _ => ""
    };

    private static string HomeworkTypeText(string? type) => type?.Trim() switch
    {
        null or "" => "Домашнее задание",
        "HomeWork" or "Homework" => "Домашнее задание",
        "Task" => "Задание",
        _ => type.Trim()
    };

    private static string HomeworkStatusText(string? status) => status?.Trim() switch
    {
        null or "" => "",
        "Sent" => "Выдано",
        "Done" or "Completed" => "Выполнено",
        "Checked" => "Проверено",
        "Overdue" => "Просрочено",
        "Draft" => "Черновик",
        _ => status.Trim()
    };

    private static string BuildRoom(string? place, string? building)
    {
        var parts = new[] { place, building }
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!.Trim())
            .Distinct(StringComparer.CurrentCultureIgnoreCase);
        return string.Join(", ", parts);
    }

    private static int GroupTypePriority(string? type) => type?.Trim() switch
    {
        "Grade" => 0,
        "Group" => 1,
        "Stream" => 2,
        "Subgroup" => 3,
        _ => 4
    };

    private static string FormatTeacherName(Person person)
    {
        if (!string.IsNullOrWhiteSpace(person.LastName))
        {
            var initials = BuildInitials(person.FirstName, person.MiddleName);
            return string.IsNullOrWhiteSpace(initials)
                ? person.LastName.Trim()
                : $"{person.LastName.Trim()} {initials}";
        }

        if (!string.IsNullOrWhiteSpace(person.ShortName))
            return person.ShortName.Trim();

        return person.DisplayName;
    }

    private static string BuildInitials(string? firstName, string? middleName)
    {
        var initials = "";
        if (!string.IsNullOrWhiteSpace(firstName))
            initials += char.ToUpperInvariant(firstName.Trim()[0]) + ".";
        if (!string.IsNullOrWhiteSpace(middleName))
            initials += char.ToUpperInvariant(middleName.Trim()[0]) + ".";
        return initials;
    }

    private async Task<IReadOnlyList<Person>> TryGetSchoolTeachersAsync(long schoolId)
    {
        if (schoolId == 0)
            return [];

        if (_schoolTeachersCache.TryGetValue(schoolId, out var cached))
            return cached;

        try
        {
            var teachers = await _api.GetSchoolTeachersAsync(schoolId);
            if (teachers.Count > 0)
                _schoolTeachersCache[schoolId] = teachers;
            return teachers;
        }
        catch (DnevnikApiException exception) when (
            exception.StatusCode != System.Net.HttpStatusCode.Unauthorized)
        {
            // Список учителей школы — необязательные данные: расписание
            // показываем и с краткими именами из ответа schedule.
            return [];
        }
    }

    private static string BuildDayDetails(IReadOnlyCollection<LessonVm> lessons)
    {
        if (lessons.Count == 0)
            return "";

        var details = LessonCountText(lessons.Count);
        var ranges = lessons
            .Select(lesson => TryParseLessonTimeRange(lesson.TimeText, out var start, out var end)
                ? (Start: start, End: end)
                : ((TimeSpan Start, TimeSpan End)?)null)
            .Where(range => range is not null)
            .Select(range => range!.Value)
            .ToList();

        if (ranges.Count > 0)
        {
            var start = ranges.Min(range => range.Start);
            var end = ranges.Max(range => range.End);
            details += $" · {start:hh\\:mm}–{end:hh\\:mm}";
        }

        return details;
    }

    private static bool TryParseLessonTimeRange(string? text, out TimeSpan start, out TimeSpan end)
    {
        start = default;
        end = default;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var match = LessonTimeRegex.Match(text);
        if (!match.Success)
            return false;

        return TimeSpan.TryParseExact(match.Groups["start"].Value, @"h\:mm", CultureInfo.InvariantCulture, out start) &&
               TimeSpan.TryParseExact(match.Groups["end"].Value, @"h\:mm", CultureInfo.InvariantCulture, out end);
    }

    private static string LessonCountText(int count)
    {
        var mod100 = count % 100;
        var mod10 = count % 10;
        var word = mod100 is >= 11 and <= 14
            ? "уроков"
            : mod10 switch
            {
                1 => "урок",
                2 or 3 or 4 => "урока",
                _ => "уроков"
            };
        return $"{count} {word}";
    }

    private static string BuildRoleLabel(IEnumerable<string> roles)
    {
        var set = roles.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var student = set.Contains("EduStudent");
        var parent = set.Contains("EduParent");
        return (student, parent) switch
        {
            (true, true) => "Ученик и родитель",
            (true, false) => "Ученик",
            (false, true) => "Родитель",
            _ => "Пользователь"
        };
    }

    private string ResolveSchoolName(long schoolId) =>
        _context?.Schools.FirstOrDefault(school => school.Id == schoolId)?.Name ?? "Школа";

    private static string FormatWeek(DateTime start)
    {
        var end = start.AddDays(6);
        if (start.Month == end.Month)
            return $"{start.Day}–{end.Day} {MonthNamesGenitive[end.Month - 1]} {end.Year}";

        return $"{start:dd.MM.yyyy} — {end:dd.MM.yyyy}";
    }

    private static string FormatDayHeader(DateTime date)
    {
        var dayName = Ru.TextInfo.ToTitleCase(date.ToString("dddd", Ru));
        return $"{dayName}, {date.Day} {MonthNamesGenitive[date.Month - 1]}";
    }

    private static string FormatHomeworkDate(DateTime date) =>
        $"{Ru.TextInfo.ToTitleCase(date.ToString("dddd", Ru))}, {date:dd.MM}";

    private static DateTime StartOfWeek(DateTime date)
    {
        var diff = (7 + (date.DayOfWeek - DayOfWeek.Monday)) % 7;
        return date.Date.AddDays(-diff);
    }

    private static string BusyTextFor(AppSection section) => section switch
    {
        AppSection.Schedule => "Загрузка расписания…",
        AppSection.Homework => "Загрузка домашних заданий…",
        AppSection.Marks => "Загрузка оценок…",
        _ => "Загрузка успеваемости…"
    };

    private static string ToUserMessage(Exception exception) => exception switch
    {
        DnevnikException dnevnikException => dnevnikException.Message,
        OperationCanceledException => "Запрос отменён.",
        _ => "Произошла ошибка. Попробуйте ещё раз."
    };

    private async Task RefreshAsync()
    {
        if (!IsAuthenticated)
            return;

        await LoadSectionAsync(SelectedSection);
    }

    private async Task PreviousWeekAsync()
    {
        if (!IsWeekSection || IsBusy)
            return;

        WeekStart = _weekStart.AddDays(-7);
        await LoadSectionAsync(SelectedSection);
    }

    private async Task NextWeekAsync()
    {
        if (!IsWeekSection || IsBusy)
            return;

        WeekStart = _weekStart.AddDays(7);
        await LoadSectionAsync(SelectedSection);
    }

    private async Task CurrentWeekAsync()
    {
        if (!IsWeekSection || IsBusy)
            return;

        WeekStart = StartOfWeek(DateTime.Today);
        await LoadSectionAsync(SelectedSection);
    }

    private void SaveTokenIfNeeded(string token, bool persist)
    {
        _settings.RememberToken = RememberToken;
        SaveSettings();

        if (!persist)
        {
            if (!RememberToken)
                TryDeleteToken();
            return;
        }

        try
        {
            _tokenStore.Save(token);
        }
        catch (Exception)
        {
            StatusMessage = "Не удалось сохранить токен в Windows Credential Manager. При следующем запуске потребуется вход.";
        }
    }

    private bool TryDeleteToken()
    {
        try
        {
            _tokenStore.Delete();
            return true;
        }
        catch (Exception)
        {
            // Удаление токена не должно мешать выходу из приложения.
            return false;
        }
    }

    private void SaveSettings()
    {
        _settingsStore.Save(new AppSettings
        {
            LastPersonId = _settings.LastPersonId,
            LastGroupId = _settings.LastGroupId,
            RememberToken = RememberToken
        });
    }

    private void ClearSessionData()
    {
        Children.Clear();
        Groups.Clear();
        _schoolTeachersCache.Clear();
        Periods.Clear();
        ScheduleDays.Clear();
        HomeworkDays.Clear();
        Homeworks.Clear();
        Marks.Clear();
        PerformanceRows.Clear();
        HasSchedule = false;
        HasHomeworks = false;
        HasMarks = false;
        HasPerformance = false;
        SelectedChild = null;
        SelectedGroup = null;
        SelectedPeriod = null;
        _schoolId = 0;
        UserDisplayName = "";
        RoleLabel = "";
        SchoolName = "";
        ClassLabel = "";
        SectionSubtitle = "";
        _scheduleSubtitle = "";
        _homeworkSubtitle = "";
        _marksSubtitle = "";
        _performanceSubtitle = "";
        LastUpdatedLabel = "";
        MarksSummary = "";
        PerformanceAverage = "—";
        PerformanceMarksCount = "0";
        PerformanceFinalCount = "0";
        PerformanceMissed = "0";
        AttendanceSummary = "";
        SelectedSection = AppSection.Schedule;
        SelectedNavigation = Navigation[0];
    }

    private void UpdateSubtitles()
    {
        _scheduleSubtitle = $"{WeekLabel} · {ClassLabel}";
        _homeworkSubtitle = $"{WeekLabel} · {ClassLabel}";
        _marksSubtitle = $"{_selectedPeriod?.DisplayName ?? "Период"} · {ClassLabel}";
        _performanceSubtitle = $"{_selectedPeriod?.DisplayName ?? "Период"} · {ClassLabel}";
        SectionSubtitle = CurrentSectionSubtitle;
    }

    private void BeginBusy(string text)
    {
        _busyDepth++;
        BusyText = text;
        IsBusy = true;
    }

    private void EndBusy()
    {
        if (_busyDepth > 0)
            _busyDepth--;
        if (_busyDepth == 0)
            IsBusy = false;
    }

    private void OpenDocumentation()
    {
        try
        {
            Process.Start(new ProcessStartInfo(DnevnikDefaults.ApiDocumentationUrl) { UseShellExecute = true });
        }
        catch (Exception)
        {
            ErrorMessage = "Не удалось открыть документацию.";
        }
    }

    public void Dispose()
    {
        _api.Dispose();
        _auth.Dispose();
    }

    private sealed class AttendanceInfo
    {
        public AttendanceInfo(int missed, string text)
        {
            Missed = missed;
            Text = text;
        }

        public int Missed { get; }
        public string Text { get; }
    }

    private sealed class ScheduleMap
    {
        public Dictionary<long, string> Subjects { get; } = [];
        public Dictionary<long, long> LessonSubjects { get; } = [];
        public Dictionary<long, long> WorkSubjects { get; } = [];
        public Dictionary<long, Work> Works { get; } = [];

        public long ResolveSubjectId(Mark mark)
        {
            if (mark.Lesson != 0 && LessonSubjects.TryGetValue(mark.Lesson, out var lessonSubject))
                return lessonSubject;
            if (mark.Work != 0 && WorkSubjects.TryGetValue(mark.Work, out var workSubject))
                return workSubject;
            return 0;
        }
    }
}
