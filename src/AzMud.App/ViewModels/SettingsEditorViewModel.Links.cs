using AzMud.Core.Model;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// cMUD's variable and alias links: ⌘-click (Ctrl+click; F12 at the caret) on a name in a script opens that setting
/// (<see cref="OpenLink"/>), and View › Back and Forward (⌘[ and ⌘]) go through the settings the links left and
/// reached, as a web browser's history does.
/// </summary>
public sealed partial class SettingsEditorViewModel
{
    private readonly List<SettingItem> _backHistory = [];
    private readonly List<SettingItem> _forwardHistory = [];

    /// <summary>Selects <paramref name="target"/> (a link's setting); the setting left is where Back returns to.</summary>
    public bool OpenLink(SettingItem target)
    {
        var from = Selected?.Model;
        if (ReferenceEquals(from, target))
        {
            SelectTab(EditorTab.Script);
            return true;
        }
        if (!SelectItem(target))
        {
            StatusText = $"“{target.Name}” is not in the package editor.";
            return false;
        }
        if (from is not null)
        {
            _backHistory.Add(from);
            _forwardHistory.Clear();
        }
        SelectTab(EditorTab.Script);
        NotifyHistory();
        return true;
    }

    /// <summary>There is a setting to go back to.</summary>
    public bool CanGoBack => _backHistory.Count > 0;

    /// <summary>There is a setting to go forward to (after Back).</summary>
    public bool CanGoForward => _forwardHistory.Count > 0;

    /// <summary>View › Back: the setting selected before the last link was followed.</summary>
    [RelayCommand(CanExecute = nameof(CanGoBack))]
    public void GoBack() => Step(_backHistory, _forwardHistory);

    /// <summary>View › Forward: the setting Back left.</summary>
    [RelayCommand(CanExecute = nameof(CanGoForward))]
    public void GoForward() => Step(_forwardHistory, _backHistory);

    /// <summary>Selects the last setting of <paramref name="from"/> still in the editor (deleted ones are skipped).</summary>
    private void Step(List<SettingItem> from, List<SettingItem> to)
    {
        while (from.Count > 0)
        {
            var item = from[^1];
            from.RemoveAt(from.Count - 1);
            var current = Selected?.Model;
            if (ReferenceEquals(item, current) || !SelectItem(item)) continue;
            if (current is not null) to.Add(current);
            break;
        }
        NotifyHistory();
    }

    private void NotifyHistory()
    {
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
        GoBackCommand.NotifyCanExecuteChanged();
        GoForwardCommand.NotifyCanExecuteChanged();
    }
}
