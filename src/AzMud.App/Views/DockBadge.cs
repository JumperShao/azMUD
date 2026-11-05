namespace AzMud.App.Views;

/// <summary>Sets the app icon's badge (the macOS Dock tile's label).</summary>
public interface IDockBadgeHost
{
    void SetBadge(string? label);
}

/// <summary>
/// The Dock icon's badge (cMUD's "Update main icon with status", <c>Activity</c>): the main window sets it from
/// <see cref="ViewModels.MainWindowViewModel.DockBadgeText"/>. <see cref="Host"/> is the macOS Dock for the real app (set
/// at start-up) and null elsewhere and in the tests, which read <see cref="Label"/>.
/// </summary>
public static class DockBadge
{
    /// <summary>Where the badge goes (null: nowhere).</summary>
    public static IDockBadgeHost? Host { get; set; }

    /// <summary>The badge shown now ("" for none).</summary>
    public static string Label { get; private set; } = "";

    public static void Set(string? label)
    {
        label ??= "";
        if (label == Label) return;
        Label = label;
        Host?.SetBadge(label);
    }
}

/// <summary>The macOS Dock tile (<see cref="MacWindows.SetDockBadge"/>).</summary>
internal sealed class MacDockBadge : IDockBadgeHost
{
    public void SetBadge(string? label) => MacWindows.SetDockBadge(label);
}
