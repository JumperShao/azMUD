using AMud.App.Services;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>Edits a copy of <see cref="AppPreferences"/>; <see cref="Accepted"/> tells the caller whether to apply it.</summary>
public sealed partial class PreferencesViewModel : ViewModelBase
{
    public PreferencesViewModel(AppPreferences current)
    {
        Result = current.Clone();
        Theme = Themes.Contains(Result.Theme) ? Result.Theme : "Dark";
        FontFamilyName = Result.FontFamily;
        FontSize = (decimal)Result.FontSize;
        ScrollbackLines = Result.ScrollbackLines;
        HistorySize = Result.HistorySize;
        WrapColumn = Result.WrapColumn;
        KeepInputSelected = Result.KeepInputSelected;
        SplitScrollback = Result.SplitScrollback;
        ScrollToEndOnInput = Result.ScrollToEndOnInput;
        WarnUndefinedVariables = Result.WarnUndefinedVariables;
        KeypadNavigation = Result.KeypadNavigation;
        ShowSessionsOnStartup = Result.ShowSessionsOnStartup;
    }

    public AppPreferences Result { get; }

    public bool Accepted { get; private set; }

    /// <summary>Installed font families (monospace ones are not flagged by Avalonia, so all are listed).</summary>
    public IReadOnlyList<string> FontFamilies { get; } =
        FontManager.Current.SystemFonts.Select(f => f.Name).Distinct().Order(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Theme choices, as stored in <see cref="AppPreferences.Theme"/>.</summary>
    public static IReadOnlyList<string> Themes { get; } = ["Dark", "Light", "System"];

    [ObservableProperty] public partial string Theme { get; set; }
    [ObservableProperty] public partial string FontFamilyName { get; set; }
    [ObservableProperty] public partial decimal? FontSize { get; set; }
    [ObservableProperty] public partial decimal? ScrollbackLines { get; set; }
    [ObservableProperty] public partial decimal? HistorySize { get; set; }
    [ObservableProperty] public partial decimal? WrapColumn { get; set; }
    [ObservableProperty] public partial bool KeepInputSelected { get; set; }
    [ObservableProperty] public partial bool SplitScrollback { get; set; }
    [ObservableProperty] public partial bool ScrollToEndOnInput { get; set; }
    [ObservableProperty] public partial bool WarnUndefinedVariables { get; set; }
    [ObservableProperty] public partial bool KeypadNavigation { get; set; }
    [ObservableProperty] public partial bool ShowSessionsOnStartup { get; set; }

    public event Action<bool>? CloseRequested;

    [RelayCommand]
    private void Ok()
    {
        Result.Theme = Theme;
        Result.FontFamily = string.IsNullOrWhiteSpace(FontFamilyName) ? PlatformInfo.DefaultMonospaceFont : FontFamilyName;
        Result.FontSize = (double)Math.Clamp(FontSize ?? 13, 6, 48);
        Result.ScrollbackLines = (int)Math.Clamp(ScrollbackLines ?? 20_000, 500, 1_000_000);
        Result.HistorySize = (int)Math.Clamp(HistorySize ?? 500, 10, 10_000);
        Result.WrapColumn = (int)Math.Clamp(WrapColumn ?? 0, 0, 1000);
        Result.KeepInputSelected = KeepInputSelected;
        Result.SplitScrollback = SplitScrollback;
        Result.ScrollToEndOnInput = ScrollToEndOnInput;
        Result.WarnUndefinedVariables = WarnUndefinedVariables;
        Result.KeypadNavigation = KeypadNavigation;
        Result.ShowSessionsOnStartup = ShowSessionsOnStartup;
        Accepted = true;
        CloseRequested?.Invoke(true);
    }

    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke(false);

    [RelayCommand]
    private void ResetFont()
    {
        FontFamilyName = PlatformInfo.DefaultMonospaceFont;
        FontSize = (decimal)PlatformInfo.DefaultFontSize;
    }
}
