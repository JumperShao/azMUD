using AzMud.App.Preferences;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// cMUD's system-menu options for the main window, in the Window menu: Stay on Top (azMUD's <c>StayOnTop</c>) and
/// Transparency (<c>%pref(Alpha)</c>). A floating panel has its own (its header's pin and ▾ › Transparency). And File ›
/// Print (the screen, the selection or the scrollback, in colour or black and white).
/// </summary>
public sealed partial class MainWindowViewModel
{
    /// <summary>The Window › Transparency choices: how transparent, in percent (0 is opaque).</summary>
    public static IReadOnlyList<int> TransparencySteps { get; } = [0, 10, 20, 30, 40, 50];

    /// <summary>Window › Stay on Top: the main window stays above azMUD's other windows while azMUD is in front.</summary>
    public bool IsStayOnTop => Prefs.GetBool("StayOnTop", null);

    [RelayCommand]
    private void ToggleStayOnTop() => Prefs.Set("StayOnTop", null, PreferenceValues.Bool(!IsStayOnTop));

    /// <summary>cMUD's <c>Alpha</c> (0–255, 255 opaque), at least <see cref="PreferenceCatalog.MinAlpha"/>.</summary>
    public int WindowAlpha => Math.Clamp(Prefs.GetInt(PreferenceCatalog.AlphaId, null), PreferenceCatalog.MinAlpha, 255);

    /// <summary>How transparent the main window is, in percent, rounded to the menu's steps' precision (0: opaque).</summary>
    public int TransparencyPercent => (int)Math.Round((255 - WindowAlpha) * 100 / 255.0);

    /// <summary>Window › Transparency › 0 %…50 %: sets <c>Alpha</c> (a number of percent, transparent).</summary>
    [RelayCommand]
    private void SetTransparency(object? percent)
    {
        var value = percent switch
        {
            int i => i,
            string s when int.TryParse(s.TrimEnd('%', ' '), out var parsed) => parsed,
            _ => 0,
        };
        var alpha = (int)Math.Round(255 * (100 - Math.Clamp(value, 0, 80)) / 100.0);
        Prefs.Set(PreferenceCatalog.AlphaId, null, PreferenceValues.Int(Math.Clamp(alpha, PreferenceCatalog.MinAlpha, 255)));
    }

    // ------------------------------------------------------------------ File › Print

    /// <summary>File › Print › Colour (cMUD's PrintColor): print in the output's colours; off, black on white.</summary>
    [ObservableProperty] public partial bool PrintInColour { get; set; } = true;

    [RelayCommand]
    private void TogglePrintColour() => PrintInColour = !PrintInColour;

    /// <summary>File › Print › Screen, Selection, Scrollback: the active tab's lines to the print dialog.</summary>
    [RelayCommand]
    private Task Print(string? scope) =>
        _active.PrintAsync(Enum.TryParse<AzMud.App.Output.PrintScope>(scope, ignoreCase: true, out var s) ? s : AzMud.App.Output.PrintScope.Screen, PrintInColour);

    /// <summary>The window preferences changed: the view follows (and the menus' check marks).</summary>
    private void RaiseWindowPreferences()
    {
        OnPropertyChanged(nameof(IsStayOnTop));
        OnPropertyChanged(nameof(WindowAlpha));
        OnPropertyChanged(nameof(TransparencyPercent));
    }
}
