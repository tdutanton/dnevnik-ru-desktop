using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using DnevnikDesktop.Core.Models;

namespace DnevnikDesktop.ViewModels;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

public sealed class RelayCommand : ICommand
{
    private readonly Action _execute;
    private readonly Func<bool>? _canExecute;

    public RelayCommand(Action execute, Func<bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;

    public void Execute(object? parameter) => _execute();

    public event EventHandler? CanExecuteChanged;

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

public sealed class AsyncRelayCommand : ICommand
{
    private readonly Func<Task> _execute;
    private readonly Func<bool>? _canExecute;
    private bool _isRunning;

    public AsyncRelayCommand(Func<Task> execute, Func<bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter) => !_isRunning && (_canExecute?.Invoke() ?? true);

    public async void Execute(object? parameter)
    {
        if (!CanExecute(parameter))
            return;

        _isRunning = true;
        RaiseCanExecuteChanged();
        try
        {
            await _execute();
        }
        finally
        {
            _isRunning = false;
            RaiseCanExecuteChanged();
        }
    }

    public event EventHandler? CanExecuteChanged;

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

public enum AppSection
{
    Schedule,
    Homework,
    Marks,
    Performance
}

public sealed class NavItem
{
    public NavItem(AppSection section, string title)
    {
        Section = section;
        Title = title;
    }

    public AppSection Section { get; }
    public string Title { get; }
}

public sealed class ChildOption
{
    public required long PersonId { get; init; }
    public required string DisplayName { get; init; }
    public IReadOnlyList<long> GroupIds { get; init; } = [];
    public IReadOnlyList<long> SchoolIds { get; init; } = [];
    public bool IsSelf { get; init; }

    public override string ToString() => DisplayName;
}

public sealed class GroupOption : ObservableObject
{
    private IReadOnlyList<Subject> _subjects = [];

    public required long Id { get; init; }
    public required string DisplayName { get; init; }
    public long SchoolId { get; init; }
    public string? Type { get; init; }
    public int StudyYear { get; init; }

    public IReadOnlyList<Subject> Subjects
    {
        get => _subjects;
        set
        {
            _subjects = value;
            OnPropertyChanged();
        }
    }

    public override string ToString() => DisplayName;
}

public sealed class PeriodOption
{
    public required long Id { get; init; }
    public required string DisplayName { get; init; }
    public DateTime? Start { get; init; }
    public DateTime? Finish { get; init; }
    public bool IsFallback { get; init; }

    public DateOnly From => DateOnly.FromDateTime(Start ?? DateTime.Today.AddMonths(-3));
    public DateOnly To => DateOnly.FromDateTime(Finish ?? DateTime.Today);

    public bool Contains(DateTime date) =>
        Start is not null && Finish is not null &&
        date.Date >= Start.Value.Date && date.Date <= Finish.Value.Date;

    public override string ToString() => DisplayName;
}

public sealed class ScheduleDayVm : ObservableObject
{
    private string _details = "";

    public required DateTime Date { get; init; }
    public required string Header { get; init; }
    public bool IsToday => Date.Date == DateTime.Today;
    public ObservableCollection<LessonVm> Lessons { get; } = [];
    public bool HasLessons => Lessons.Count > 0;
    public string EmptyText => Date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday
        ? "Выходной"
        : "Уроков нет";

    public string Details
    {
        get => _details;
        set
        {
            if (SetProperty(ref _details, value))
                OnPropertyChanged(nameof(HasDetails));
        }
    }

    public bool HasDetails => !string.IsNullOrWhiteSpace(Details);

    public void NotifyFilled()
    {
        OnPropertyChanged(nameof(HasLessons));
        OnPropertyChanged(nameof(EmptyText));
    }
}

public sealed class LessonVm
{
    public required int Number { get; init; }
    public string NumberText => Number > 0 ? Number.ToString() : "•";
    public string TimeText { get; init; } = "—";
    public string Subject { get; init; } = "Предмет не указан";
    public string Teacher { get; init; } = "";
    public string Room { get; init; } = "";
    public string Status { get; init; } = "";
    public bool IsCancelled { get; init; }
    public bool HasTeacher => !string.IsNullOrWhiteSpace(Teacher);
    public bool HasRoom => !string.IsNullOrWhiteSpace(Room);
    public bool HasStatus => !string.IsNullOrWhiteSpace(Status);
    public bool HasHomework => !string.IsNullOrWhiteSpace(Homework);
    public string Homework { get; init; } = "";
}

public sealed class HomeworkVm
{
    public DateTime? Date { get; init; }
    public string DateLabel { get; init; } = "";
    public string Subject { get; init; } = "Предмет не указан";
    public string Text { get; init; } = "Без описания";
    public string Type { get; init; } = "Домашнее задание";
    public string Teacher { get; init; } = "";
    public string Status { get; init; } = "";
    public string Meta { get; init; } = "";
    public bool IsImportant { get; init; }
}

public sealed class MarkVm
{
    public DateTime? Date { get; init; }
    public string DateLabel { get; init; } = "";
    public string Subject { get; init; } = "Предмет не определён";
    public string Value { get; init; } = "—";
    public string Mood { get; init; } = "";
    public string Work { get; init; } = "";
    public bool HasWork => !string.IsNullOrWhiteSpace(Work);
}

public sealed class HomeworkDayVm
{
    public DateTime? Date { get; init; }
    public required string Header { get; init; }
    public bool IsToday => Date?.Date == DateTime.Today;
    public ObservableCollection<HomeworkVm> Items { get; } = [];
}

public sealed class PerformanceRowVm
{
    public required string Subject { get; init; }
    public string FinalMark { get; init; } = "—";
    public string Average { get; init; } = "—";
    public int MarksCount { get; init; }
    public string LastMarkDate { get; init; } = "—";
    public string MarksPreview { get; init; } = "";
}
