using AzMud.App.Services;
using Avalonia;
using Avalonia.Media;

namespace AzMud.App.Controls;

/// <summary>
/// cMUD's editor font (<c>EditorFontName</c>, <c>EditorFontSize</c>: the Text Editor style) for every
/// <see cref="ScriptEditor"/>: the package editor's script boxes, the XML view and the other script editors. They take the
/// app resources <see cref="FamilyKey"/> and <see cref="SizeKey"/> (their style in <c>Styles/Controls.axaml</c>).
/// </summary>
public static class ScriptEditorFont
{
    /// <summary>The resource with the editors' font family (the monospace font when no font is set).</summary>
    public const string FamilyKey = "ScriptEditorFontFamily";

    /// <summary>The resource with the editors' font size.</summary>
    public const string SizeKey = "ScriptEditorFontSize";

    /// <summary>The editors' size when <c>EditorFontSize</c> is 0 (the windows' text size, as before the preference).</summary>
    public const double DefaultSize = 14;

    /// <summary>The font family and size now (tests).</summary>
    public static (string Family, double Size) Current { get; private set; } = ("", DefaultSize);

    /// <summary>Sets the editors' font: <paramref name="name"/> (empty: the monospace font) at <paramref name="size"/> points (0: the default).</summary>
    public static void Apply(string? name, double size)
    {
        var family = string.IsNullOrWhiteSpace(name) ? PlatformInfo.DefaultMonospaceFont : name.Trim();
        var points = size > 0 ? Math.Clamp(size, 6, 72) : DefaultSize;
        Current = (family, points);
        if (Application.Current is not { } app) return;
        app.Resources[FamilyKey] = new FontFamily(family);
        app.Resources[SizeKey] = points;
    }
}
