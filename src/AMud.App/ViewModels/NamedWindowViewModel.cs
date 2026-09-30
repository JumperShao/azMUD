using AMud.App.Output;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>
/// A named output window (cMUD <c>#WINDOW</c>/<c>#WIN</c>, <c>#CAPTURE</c>, MXP <c>&lt;DEST&gt;</c>), created on its first
/// text and shown as a tab of the window pane below the main output. Closing the tab removes it (a later
/// <c>#WIN</c> creates it again, empty).
/// </summary>
public sealed partial class NamedWindowViewModel(string name, int capacity, Action<NamedWindowViewModel> close,
    DisplaySettings? display = null, System.Windows.Input.ICommand? linkCommand = null) : ViewModelBase
{
    /// <summary>The fonts it is shown with (the session's display settings).</summary>
    public DisplaySettings Display { get; } = display ?? new DisplaySettings();

    /// <summary>Runs a clicked link (the session's link handler).</summary>
    public System.Windows.Input.ICommand? LinkCommand { get; } = linkCommand;

    /// <summary>The window name as scripts use it (matched case-insensitively).</summary>
    public string Name { get; } = name;

    public OutputBuffer Output { get; } = new(capacity);

    /// <summary>Web addresses in its text are links (the session's <c>UrlLinks</c> preference).</summary>
    [ObservableProperty] public partial bool DetectUrls { get; set; } = true;

    /// <summary>The window shows a timestamp column (the session's <c>ShowTime</c>, or <c>ShowTimeWindows</c>).</summary>
    [ObservableProperty] public partial bool ShowTimestamps { get; set; }

    /// <summary>The timestamps are the time since the previous line (<c>DeltaTime</c>).</summary>
    [ObservableProperty] public partial bool DeltaTimestamps { get; set; }

    /// <summary>The timestamps' <c>%time</c> format (the session's).</summary>
    [ObservableProperty] public partial string TimestampFormat { get; set; } = AMud.App.Preferences.PreferenceCatalog.DefaultTimestampFormat;

    /// <summary>#STYLE 3's colour of the timestamps, or null.</summary>
    [ObservableProperty] public partial Avalonia.Media.IBrush? TimestampForeground { get; set; }

    /// <summary>The colour behind selected text (<c>HighlightColor</c>), or null for the theme's.</summary>
    [ObservableProperty] public partial Avalonia.Media.IBrush? SelectionBrush { get; set; }

    /// <summary>The window's text colour (an imported cMUD window's style), or null for the theme's.</summary>
    [ObservableProperty] public partial Avalonia.Media.IBrush? WindowForeground { get; set; }

    /// <summary>The window's background, or null for the theme's.</summary>
    [ObservableProperty] public partial Avalonia.Media.IBrush? WindowBackground { get; set; }

    /// <summary>Hidden by %autohide (its tab is not shown until it is shown again).</summary>
    [ObservableProperty] public partial bool IsHidden { get; set; }

    [RelayCommand]
    private void Close() => close(this);
}
