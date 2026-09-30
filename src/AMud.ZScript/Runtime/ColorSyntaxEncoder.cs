using System.Text;
using AMud.Core.Model;
using AMud.Core.Text;

namespace AMud.ZScript.Runtime;

/// <summary>
/// cMUD's colour syntax: coloured text turned into the MUD's colour codes (<c>%colorsyntax</c>, and pasting coloured text
/// from the output into the command line). The codes are the <c>colstxFore0..15</c>/<c>colstxBack0..7</c> preferences,
/// else the profile's MUD colour codes (<see cref="Profile.ColorCodes"/>); the commands are the <c>colsyxFore</c>
/// (F = the code), <c>colsyxBack</c> (B = the code) and <c>colsyxReset</c> preferences, else the colour-code escape
/// character followed by the code.
/// </summary>
public static class ColorSyntaxEncoder
{
    /// <summary>
    /// <paramref name="line"/> with the colour commands inserted where its colours change. <paramref name="dosIndex"/>
    /// gives the cMUD colour number (0–15, DOS order) of a colour, or -1; by default the exact colours of
    /// <see cref="Colors.Dos"/>.
    /// </summary>
    public static string Encode(Profile profile, StyledLine line, Func<RgbColor, int>? dosIndex = null)
    {
        dosIndex ??= c => Array.IndexOf(Colors.Dos, c);
        string? Pref(string id) => profile.Options.GetValueOrDefault("pref." + id) is { Length: > 0 } v ? v : null;
        var codes = profile.ColorCodes;
        var escape = codes.EscapeChar?.ToString() ?? "@";
        var foreCommand = Pref("colsyxFore") ?? escape + "F";
        var backCommand = Pref("colsyxBack");
        var reset = Pref("colsyxReset");
        string? ForeCode(int dos) => Pref("colstxFore" + dos) ?? (dos >= 1 && dos <= codes.EffectiveCodes.Count ? codes.EffectiveCodes[dos - 1] : null);
        string? BackCode(int dos) => Pref("colstxBack" + dos);

        var sb = new StringBuilder();
        TextStyle? previous = null;
        foreach (var run in line.Runs)
        {
            var style = run.Style;
            if (previous is null || style.Foreground != previous.Value.Foreground || style.Background != previous.Value.Background)
            {
                if (style.Foreground.IsDefault && style.Background.IsDefault)
                {
                    if (previous is not null && reset is not null) sb.Append(reset);
                }
                else
                {
                    var fg = style.Foreground.IsDefault ? -1 : dosIndex(style.Foreground);
                    if (fg >= 0 && (style.Attributes & TextAttributes.Bold) != 0 && fg < 8) fg += 8;
                    if (fg >= 0 && ForeCode(fg) is { } fc) sb.Append(Substitute(foreCommand, 'F', fc));
                    var bg = style.Background.IsDefault ? -1 : dosIndex(style.Background);
                    if (bg >= 0 && backCommand is not null && BackCode(bg) is { } bc) sb.Append(Substitute(backCommand, 'B', bc));
                }
            }
            sb.Append(run.Text);
            previous = style;
        }
        return sb.ToString();
    }

    /// <summary>Replaces the last <paramref name="placeholder"/> of a colour command with the code.</summary>
    private static string Substitute(string command, char placeholder, string code)
    {
        var at = command.LastIndexOf(placeholder);
        return at < 0 ? command + code : command[..at] + code + command[(at + 1)..];
    }
}
