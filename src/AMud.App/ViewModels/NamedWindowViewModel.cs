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

    /// <summary>Hidden by %autohide (its tab is not shown until it is shown again).</summary>
    [ObservableProperty] public partial bool IsHidden { get; set; }

    [RelayCommand]
    private void Close() => close(this);
}
