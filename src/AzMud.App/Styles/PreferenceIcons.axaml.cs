using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;

namespace AzMud.App.Styles;

/// <summary>The Preferences window's icons (<c>PreferenceIcons.axaml</c>): one per category, and the rows' hints.</summary>
public partial class PreferenceIcons : ResourceDictionary
{
    private static readonly Lazy<PreferenceIcons> Shared = new(() => new PreferenceIcons());

    public PreferenceIcons()
    {
        AvaloniaXamlLoader.Load(this);
    }

    /// <summary>A category's icon: <c>PrefIcon&lt;Category&gt;</c> (the name's letters and digits), else <c>PrefIconDefault</c>.</summary>
    public static Geometry? ForCategory(string? category)
    {
        var key = "PrefIcon" + string.Concat((category ?? "").Where(char.IsLetterOrDigit));
        var icons = Shared.Value;
        return (icons.TryGetValue(key, out var icon) ? icon : icons["PrefIconDefault"]) as Geometry;
    }
}
