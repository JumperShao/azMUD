using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// cMUD's Window Options for a capture window (#WIN, #CAPTURE, MXP &lt;DEST&gt;; "right-clicking the window and selecting
/// Window Options"): its own command line and status bar, how many lines it keeps (cMUD's child-window scrollback,
/// <c>MemChild</c>, unless the window has its own), word wrap and timestamps. A draft: nothing changes until Save.
/// </summary>
public sealed partial class WindowOptionsViewModel : ViewModelBase
{
    /// <summary>The timestamp choices: the session's (<c>ShowTimeWindows</c>), always, never.</summary>
    public static IReadOnlyList<string> TimestampChoices { get; } = ["As the session's windows", "Always", "Never"];

    public WindowOptionsViewModel(NamedWindowViewModel window, int sessionScrollback)
    {
        Window = window;
        SessionScrollback = sessionScrollback;
        HasCommandLine = window.HasCommandLine;
        HasStatusBar = window.HasStatusBar;
        WordWrap = window.WordWrap;
        OwnScrollback = window.ScrollbackLines > 0;
        ScrollbackLines = window.ScrollbackLines > 0 ? window.ScrollbackLines : sessionScrollback;
        TimestampIndex = window.Timestamps switch { "1" => 1, "0" => 2, _ => 0 };
    }

    /// <summary>The window the options are for.</summary>
    public NamedWindowViewModel Window { get; }

    public string Title => $"Window Options — {Window.Name}";

    /// <summary>The session's scrollback for capture windows (<c>MemChild</c>).</summary>
    public int SessionScrollback { get; }

    [ObservableProperty] public partial bool HasCommandLine { get; set; }

    [ObservableProperty] public partial bool HasStatusBar { get; set; }

    [ObservableProperty] public partial bool WordWrap { get; set; }

    /// <summary>The window keeps its own number of lines (off: the session's <c>MemChild</c>).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScrollbackHint))]
    public partial bool OwnScrollback { get; set; }

    /// <summary>The lines it keeps when <see cref="OwnScrollback"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScrollbackHint))]
    public partial int ScrollbackLines { get; set; }

    /// <summary>0 the session's, 1 always, 2 never (<see cref="TimestampChoices"/>).</summary>
    [ObservableProperty] public partial int TimestampIndex { get; set; }

    public string ScrollbackHint => OwnScrollback
        ? $"Keeps the last {Math.Max(MinScrollback, ScrollbackLines):N0} lines."
        : $"Keeps as many lines as the session's capture windows ({SessionScrollback:N0}, Preferences › Session › Scrollback).";

    /// <summary>The fewest lines a window keeps.</summary>
    public const int MinScrollback = 100; // the output buffer's least

    /// <summary>The most lines a window keeps.</summary>
    public const int MaxScrollback = 1_000_000;

    /// <summary>Save was pressed: the window and the profile have the options.</summary>
    public bool Saved { get; private set; }

    /// <summary>Raised by Save and Cancel (the dialog closes).</summary>
    public event EventHandler? CloseRequested;

    [RelayCommand]
    private void Save()
    {
        Window.HasCommandLine = HasCommandLine;
        Window.HasStatusBar = HasStatusBar;
        Window.WordWrap = WordWrap;
        Window.ScrollbackLines = OwnScrollback ? Math.Clamp(ScrollbackLines, MinScrollback, MaxScrollback) : 0;
        Window.Timestamps = TimestampIndex switch { 1 => "1", 2 => "0", _ => "" };
        Saved = true;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke(this, EventArgs.Empty);
}
