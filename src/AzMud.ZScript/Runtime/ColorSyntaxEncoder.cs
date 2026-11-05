using System.Text;
using AzMud.Core.Model;
using AzMud.Core.Text;

namespace AzMud.ZScript.Runtime;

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
        TextStyle? previous = null;
        return Encode(profile, line, dosIndex, ref previous);
    }

    /// <summary>
    /// Text copied from the output and pasted into the command line, line by line: no colour command for the colour the
    /// text starts in (so a copy in one colour pastes as plain text), then one wherever the colour changes, also from one
    /// line to the next.
    /// </summary>
    public static IEnumerable<string> EncodePasted(Profile profile, IEnumerable<StyledLine> lines, Func<RgbColor, int>? dosIndex = null)
    {
        TextStyle? previous = null;
        foreach (var line in lines)
        {
            previous ??= line.Runs.FirstOrDefault() is { } first ? first.Style : null;
            yield return Encode(profile, line, dosIndex, ref previous);
        }
    }

    private static string Encode(Profile profile, StyledLine line, Func<RgbColor, int>? dosIndex, ref TextStyle? previous)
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
        // A colour outside the 16 (xterm's 256: Aardwolf's @x000-@x255): its number in the 256-colour command. azMUD's own
        // colsyx256, N the number in three digits; by default the code prefix, x and the number (@x196).
        var command256 = Pref("colsyx256") ?? escape + "xN";

        var sb = new StringBuilder();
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
                    else if (fg < 0 && !style.Foreground.IsDefault && Xterm256Index(style.Foreground) is var x and >= 0)
                        sb.Append(Substitute(command256, 'N', x.ToString("D3", System.Globalization.CultureInfo.InvariantCulture)));
                    var bg = style.Background.IsDefault ? -1 : dosIndex(style.Background);
                    if (bg >= 0 && backCommand is not null && BackCode(bg) is { } bc) sb.Append(Substitute(backCommand, 'B', bc));
                }
            }
            sb.Append(run.Text);
            previous = style;
        }
        return sb.ToString();
    }

    /// <summary>
    /// The xterm 256-colour number (16–255) closest to <paramref name="c"/>: the 6×6×6 colour cube or the 24 greys, as
    /// MUDs' 256-colour codes send them, so a colour the MUD sent as 38;5;n comes back as n.
    /// </summary>
    public static int Xterm256Index(RgbColor c)
    {
        static int Level(int v) => v < 48 ? 0 : v < 115 ? 1 : (v - 35) / 40;
        static int CubeValue(int l) => l == 0 ? 0 : 55 + l * 40;
        int r = Level(c.R), g = Level(c.G), b = Level(c.B);
        var cube = 16 + 36 * r + 6 * g + b;
        var cubeDistance = Sq(c.R - CubeValue(r)) + Sq(c.G - CubeValue(g)) + Sq(c.B - CubeValue(b));
        var average = (c.R + c.G + c.B) / 3;
        var greyIndex = Math.Clamp((average - 8 + 5) / 10, 0, 23);
        var grey = 8 + greyIndex * 10;
        var greyDistance = Sq(c.R - grey) + Sq(c.G - grey) + Sq(c.B - grey);
        return greyDistance < cubeDistance ? 232 + greyIndex : cube;
        static int Sq(int v) => v * v;
    }

    /// <summary>Replaces the last <paramref name="placeholder"/> of a colour command with the code.</summary>
    private static string Substitute(string command, char placeholder, string code)
    {
        var at = command.LastIndexOf(placeholder);
        return at < 0 ? command + code : command[..at] + code + command[(at + 1)..];
    }
}
