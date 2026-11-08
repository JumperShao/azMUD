using AzMud.App.Preferences;
using AzMud.App.Services;
using Avalonia.Controls;
using Avalonia.Media.Imaging;

namespace AzMud.App.Views;

/// <summary>One icon in the picker: what it is called and looks like.</summary>
public sealed record AppIconTile(string Id, string Name, string Description, Bitmap? Picture);

/// <summary>
/// Choose azMUD's Icon: asked once, at the first launch (until <see cref="PreferenceCatalog.AppIconChosenId"/> is set).
/// Clicking an icon tries it (the windows and the Dock or taskbar; not the installed app); Use This Icon keeps it (the <c>AppIcon</c>
/// preference), Not Now (or closing the window) goes back to the icon in use before. Either answer is final: the window is
/// not shown again, and Preferences › User Interface › Window options › App icon changes the icon from then on.
/// <para>That row's Choose Icon… opens it again (<see cref="ChooseAsync"/>): then it stores nothing, closes with the icon
/// picked (Use This Icon) or null (Cancel), and puts the icon in use back, since the Preferences window's OK keeps the
/// choice.</para>
/// </summary>
public partial class AppIconPickerWindow : Window
{
    private readonly PreferenceService? _prefs;
    private readonly string _before;
    private readonly bool _choosing;
    private bool _answered;

    public AppIconPickerWindow() : this(null)
    {
    }

    /// <param name="prefs">The first-launch question: the answer is stored there.</param>
    /// <param name="choosing">From Preferences (<see cref="ChooseAsync"/>): <paramref name="selected"/> is selected, nothing is stored.</param>
    public AppIconPickerWindow(PreferenceService? prefs, bool choosing = false, string? selected = null)
    {
        _prefs = prefs;
        _choosing = choosing;
        _before = AppIcons.Current;
        InitializeComponent();
        if (choosing)
        {
            NotNowButton.Content = "Cancel";
            ToolTip.SetTip(NotNowButton, null);
            Hint.Text = "It shows in the Dock or the taskbar and on azMUD's windows. Click one to try it; OK in Preferences keeps it.";
        }
        var tiles = AppIcons.All.Select(c => new AppIconTile(c.Id, c.Name, c.Description, AppIcons.Picture(c.Id))).ToList();
        Choices.ItemsSource = tiles;
        var initial = selected ?? _before;
        Choices.SelectedItem = tiles.FirstOrDefault(t => t.Id == initial) ?? tiles[0];
        Choices.SelectionChanged += (_, _) =>
        {
            if (Choices.SelectedItem is AppIconTile tile) AppIcons.Apply(tile.Id, preview: true);
        };
        UseButton.Click += (_, _) => Answer(Selected);
        NotNowButton.Click += (_, _) => Answer(null);
        Opened += (_, _) => Choices.Focus();
        Closing += (_, _) =>
        {
            if (!_answered) Record(null); // closed with the window's button: as Not Now
        };
    }

    /// <summary>The icon selected now.</summary>
    public string Selected => (Choices.SelectedItem as AppIconTile)?.Id ?? _before;

    /// <summary>Use This Icon (<paramref name="id"/>) or Not Now / Cancel (null), then close.</summary>
    public void Answer(string? id)
    {
        Record(id);
        Close(_choosing ? id : null);
    }

    private void Record(string? id)
    {
        if (_answered) return;
        _answered = true;
        if (_choosing)
        {
            AppIcons.Apply(_before, preview: true); // the tries end; OK in Preferences applies the choice
            return;
        }
        // Not Now: the icon in use before the picker opened, which is what the preference still says.
        AppIcons.Apply(id ?? _before);
        if (_prefs is null) return;
        var edits = new List<PreferenceEdit>
        {
            new(_prefs.Definition(PreferenceCatalog.AppIconChosenId), null, "1"),
        };
        if (id is not null) edits.Add(new(_prefs.Definition(PreferenceCatalog.AppIconId), null, id));
        _prefs.Apply(edits);
    }

    /// <summary>
    /// Preferences' Choose Icon…: the picker over <paramref name="owner"/> with <paramref name="current"/> selected; the icon
    /// picked, or null when it was cancelled.
    /// </summary>
    public static Task<string?> ChooseAsync(Window owner, string current) =>
        new AppIconPickerWindow(null, choosing: true, selected: current).ShowDialog<string?>(owner);

    /// <summary>
    /// Shows the picker over <paramref name="owner"/> when it has not been answered yet; returns the window, or null when
    /// none was shown.
    /// </summary>
    public static AppIconPickerWindow? ShowIfNotAnswered(Window owner, PreferenceService prefs)
    {
        if (prefs.GetBool(PreferenceCatalog.AppIconChosenId, null)) return null;
        var picker = new AppIconPickerWindow(prefs);
        _ = picker.ShowDialog(owner);
        return picker;
    }
}
