using AzMud.App.Preferences;
using AzMud.App.ViewModels;
using AzMud.Core.Model;
using AzMud.Import.Cmud;

namespace AzMud.App.Services;

/// <summary>
/// The colours of an imported cMUD package's <c>config</c> rows, applied to the session the first time it opens.
/// </summary>
/// <remarks>
/// The <c>config</c> table's preference numbers are not documented (docs/formats/cmud-package-pkg.md §2.3). Two carry
/// a window's text style in <c>#STYLE</c> form (<c>fore:clSilver,back:clBlack,size:17,font:Courier</c>): 350 on the
/// session's own window (parent 0) and 376 on each capture window (parent = the window's row). Their colours become the
/// session's <c>DefColor</c>/<c>DefBackColor</c> and the named windows' text and background colours; a value the
/// session already has is kept. The fonts and sizes in the same rows are not applied (a Windows font at a Windows size
/// rarely suits the Mac), and no other row is mapped: 19, 25, 28, 295, 341 (booleans and a number of unknown meaning),
/// 290/291 (window geometry, which the dock layout replaces), 333/334 (per-window booleans), 392 and 420 (an empty
/// string and a GUID). The rows mapped elsewhere are 51 (session icon), 141–155/164/168 (MUD colour codes), 294 (map
/// file) and 397 (character).
/// </remarks>
public static class CmudConfigColors
{
    /// <summary>The session window's style row.</summary>
    public const int SessionStyle = 350;

    /// <summary>A capture window's style row.</summary>
    public const int WindowStyle = 376;

    /// <summary>Profile option marking a profile whose config colours were applied.</summary>
    public const string MarkerKey = "azmud.cmudconfig.colors";

    /// <summary>The profile option of a named window's text colour (<c>#RRGGBB</c>).</summary>
    public static string WindowForeKey(string window) => $"azmud.window.{window.Trim().ToLowerInvariant()}.fore";

    /// <summary>The profile option of a named window's background.</summary>
    public static string WindowBackKey(string window) => $"azmud.window.{window.Trim().ToLowerInvariant()}.back";

    /// <summary>Applies the config colours of <paramref name="profile"/> once; true when the profile changed.</summary>
    public static bool Apply(Profile profile)
    {
        if (profile.Options.ContainsKey(MarkerKey) || profile.TryGetCmudData() is not { Config.Count: > 0 } data) return false;
        if (data.FindConfig(SessionStyle)?.ValStr is { Length: > 0 } spec)
        {
            var (fore, back) = Colors(spec);
            if (fore is not null) profile.Options.TryAdd("pref.DefColor", fore);
            if (back is not null) profile.Options.TryAdd("pref.DefBackColor", back);
        }
        foreach (var entry in data.Config.Where(c => c.PreferenceId.Value == WindowStyle && c.Parent.Or(0) != 0 && c.ValStr is { Length: > 0 }))
        {
            if (WindowName(profile, data, entry.Parent.Or(0)) is not { } name) continue;
            var (fore, back) = Colors(entry.ValStr!);
            if (fore is not null) profile.Options.TryAdd(WindowForeKey(name), fore);
            if (back is not null) profile.Options.TryAdd(WindowBackKey(name), back);
        }
        profile.Options[MarkerKey] = "1";
        return true;
    }

    /// <summary>The colours of a <c>#STYLE</c>-form spec, as <c>#RRGGBB</c> (null when it has none).</summary>
    public static (string? Fore, string? Back) Colors(string spec)
    {
        string? fore = null, back = null;
        foreach (var part in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var colon = part.IndexOf(':');
            if (colon <= 0) continue;
            var key = part[..colon].Trim().ToLowerInvariant();
            var value = part[(colon + 1)..].Trim();
            if (key is not ("fore" or "back") || StatusStripViewModel.ParseColor(value) is not { } c) continue;
            var hex = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            if (key == "fore") fore = hex;
            else back = hex;
        }
        return (fore, back);
    }

    /// <summary>The name of the window whose package row is <paramref name="rowId"/>.</summary>
    private static string? WindowName(Profile profile, CmudProfileData data, long rowId)
    {
        var id = data.Items.FirstOrDefault(kv => kv.Value.PackageRow is { } row && row.Id == rowId).Key;
        if (id is null) return null;
        return profile.Root.Descendants().OfType<ClassFolder>().FirstOrDefault(c => c.Id == id)?.Name is { Length: > 0 } name ? name : null;
    }

    /// <summary>The colour a preference-style hex string gives, for the named windows.</summary>
    internal static Avalonia.Media.IBrush? Brush(string? hex) =>
        PreferenceValues.ParseColor(hex) is { } c ? new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.FromRgb(c.R, c.G, c.B)) : null;
}
