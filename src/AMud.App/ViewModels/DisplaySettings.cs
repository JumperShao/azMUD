using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AMud.App.ViewModels;

/// <summary>
/// App-wide display settings that every session tab shows (from the preferences): the output font, split scrollback
/// and the wrap column. Shared by the session view models, so views bind to it directly
/// instead of reaching up to the window's data context.
/// </summary>
public sealed partial class DisplaySettings : ViewModelBase
{
    [ObservableProperty] public partial FontFamily OutputFont { get; set; } = FontFamily.Default;

    [ObservableProperty] public partial double OutputFontSize { get; set; } = 13;

    [ObservableProperty] public partial bool SplitScrollback { get; set; } = true;

    /// <summary>The preferences' wrap column (0 = window width); #WRAP overrides it per session.</summary>
    [ObservableProperty] public partial int WrapColumn { get; set; }
}
