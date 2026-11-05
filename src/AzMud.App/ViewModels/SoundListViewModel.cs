using System.Collections.ObjectModel;
using AzMud.App.Sound;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// Options › MSP Sounds… (cMUD's MSP Sounds page): the sounds the MUD asked for, filtered by class (-All- by default).
/// The selected sound shows its class and trigger; its URL and file can be changed, it can be played, and it (or its
/// whole class) can be switched off. Sounds that could not be found are marked. Edits are kept until Save; Cancel
/// throws them away.
/// </summary>
public sealed partial class SoundListViewModel : ViewModelBase
{
    public const string AllClasses = "-All-";

    private readonly SoundList _list;
    private readonly Action<string>? _play;
    private readonly List<SoundRowViewModel> _all;
    private readonly HashSet<string> _classesOff;

    public SoundListViewModel(SoundList list, Action<string>? play = null)
    {
        _list = list;
        _play = play;
        _all = list.Entries.Select(e => new SoundRowViewModel(e, OnRowChanged)).ToList();
        _classesOff = new HashSet<string>(list.ClassesOff, StringComparer.OrdinalIgnoreCase);
        Classes = [AllClasses, .. _all.Select(r => r.Class).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];
        Filter();
        Selected = Rows.FirstOrDefault();
    }

    public ObservableCollection<SoundRowViewModel> Rows { get; } = [];

    /// <summary>The class filter's choices: -All- and every class received.</summary>
    public IReadOnlyList<string> Classes { get; }

    [ObservableProperty] public partial string SelectedClass { get; set; } = AllClasses;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(ClassEnabled), nameof(HasClass))]
    [NotifyCanExecuteChangedFor(nameof(PlayCommand))]
    public partial SoundRowViewModel? Selected { get; set; }

    public bool HasSelection => Selected is not null;

    public bool HasClass => Selected is { Class.Length: > 0 };

    /// <summary>Something differs from the list as it was opened.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool HasChanges { get; private set; }

    public string Summary => _all.Count == 0
        ? "No sounds yet: the MUD's sounds are listed here as they arrive."
        : $"{_all.Count} sound{(_all.Count == 1 ? "" : "s")}, {_all.Count(r => r.Missing)} not found.";

    /// <summary>cMUD's class switch for the selected sound's class.</summary>
    public bool ClassEnabled
    {
        get => Selected is not { Class.Length: > 0 } s || !_classesOff.Contains(s.Class);
        set
        {
            if (Selected is not { Class.Length: > 0 } s || value == ClassEnabled) return;
            if (value) _classesOff.Remove(s.Class);
            else _classesOff.Add(s.Class);
            HasChanges = true;
            OnPropertyChanged();
        }
    }

    /// <summary>Raised when the window should close (Save or Cancel).</summary>
    public event Action? CloseRequested;

    partial void OnSelectedClassChanged(string value) => Filter();

    private void Filter()
    {
        var selected = Selected;
        Rows.Clear();
        foreach (var r in _all.Where(r => SelectedClass == AllClasses || string.Equals(r.Class, SelectedClass, StringComparison.OrdinalIgnoreCase)))
            Rows.Add(r);
        Selected = selected is not null && Rows.Contains(selected) ? selected : Rows.FirstOrDefault();
    }

    private void OnRowChanged() => HasChanges = true;

    private bool CanPlay() => Selected is not null;

    /// <summary>Plays the selected sound: the user's file, else the file last played for it.</summary>
    [RelayCommand(CanExecute = nameof(CanPlay))]
    private void Play()
    {
        if (Selected is not { } s) return;
        var file = s.File.Length > 0 ? s.File : s.Resolved ?? s.Name;
        _play?.Invoke(file);
    }

    [RelayCommand(CanExecute = nameof(HasChanges))]
    private void Save()
    {
        _list.Apply(_all.Select(r => r.ToEntry()), _classesOff);
        HasChanges = false;
        Saved = true;
        CloseRequested?.Invoke();
    }

    /// <summary>The list was saved (the profile changed).</summary>
    public bool Saved { get; private set; }

    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke();
}

/// <summary>A sound of the MSP Sounds window (a draft of a <see cref="SoundListEntry"/>).</summary>
public sealed partial class SoundRowViewModel : ViewModelBase
{
    private readonly SoundListEntry _entry;
    private readonly Action _changed;

    public SoundRowViewModel(SoundListEntry entry, Action changed)
    {
        _entry = entry;
        _changed = changed;
        _enabled = entry.Enabled;
        _url = entry.Url;
        _file = entry.File;
    }

    public string Name => _entry.Name;

    public string Class => _entry.Class;

    public string Kind => _entry.IsMusic ? "music" : "sound";

    public string Trigger => _entry.Trigger;

    public string? Resolved => _entry.Resolved;

    /// <summary>Not found on disk (and not downloaded): cMUD shows it in red.</summary>
    public bool Missing => _entry.Missing;

    public string CountText => _entry.Count == 0 ? "" : $"{_entry.Count}×";

    private bool _enabled;
    private string _url, _file;

    /// <summary>cMUD's "Enable this sound".</summary>
    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (SetProperty(ref _enabled, value)) _changed();
        }
    }

    /// <summary>Where it is downloaded from.</summary>
    public string Url
    {
        get => _url;
        set
        {
            if (SetProperty(ref _url, value ?? "")) _changed();
        }
    }

    /// <summary>The file played instead of the MUD's (empty: the MUD's).</summary>
    public string File
    {
        get => _file;
        set
        {
            if (SetProperty(ref _file, value ?? "")) _changed();
        }
    }

    internal SoundListEntry ToEntry()
    {
        var e = _entry.Clone();
        e.Enabled = Enabled;
        e.Url = Url;
        e.File = File;
        return e;
    }
}
