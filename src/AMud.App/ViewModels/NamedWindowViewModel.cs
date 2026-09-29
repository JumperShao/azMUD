using AMud.App.Output;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>
/// A named output window (cMUD <c>#WINDOW</c>/<c>#WIN</c>, <c>#CAPTURE</c>, MXP <c>&lt;DEST&gt;</c>), created on its first
/// text and shown as a tab of the window pane below the main output. Closing the tab removes it (a later
/// <c>#WIN</c> creates it again, empty).
/// </summary>
public sealed partial class NamedWindowViewModel(string name, int capacity, Action<NamedWindowViewModel> close) : ViewModelBase
{
    /// <summary>The window name as scripts use it (matched case-insensitively).</summary>
    public string Name { get; } = name;

    public OutputBuffer Output { get; } = new(capacity);

    [RelayCommand]
    private void Close() => close(this);
}
