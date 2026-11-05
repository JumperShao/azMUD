using System.Globalization;
using System.Text;
using AzMud.Core.Model;

namespace AzMud.Client.Ansi;

/// <summary>
/// Translates in-band MUD colour codes (cMUD "MUD color codes", e.g. Aardwolf's <c>@R</c>) into ANSI escape sequences
/// before the text reaches the ANSI parser. With the escape character <c>@</c>:
/// <c>@&lt;letter&gt;</c> selects one of the 15 colours of <see cref="ColorCodeOptions.EffectiveCodes"/> (DOS order),
/// <c>@x&lt;nnn&gt;</c> an xterm 256-colour index, and <c>@@</c> is a literal <c>@</c>. Anything else is left as it is.
/// The translator is stateful: a code split across two network chunks is completed with the next chunk.
/// </summary>
public sealed class ColorCodeTranslator
{
    private readonly char _escape;
    private readonly Dictionary<char, int> _codes = new();
    private string _pending = "";

    public ColorCodeTranslator(ColorCodeOptions options)
    {
        _escape = options.EscapeChar ?? '@';
        var codes = options.EffectiveCodes;
        for (var i = 0; i < codes.Count && i < 15; i++)
            if (codes[i] is { Length: > 0 } c) _codes.TryAdd(c[0], CmudColors.AnsiIndexOfDos(i + 1));
    }

    /// <summary>Creates a translator when translation is enabled for the profile, otherwise null.</summary>
    public static ColorCodeTranslator? For(Profile profile) =>
        profile.ColorCodes is { Enabled: true } o && o.EscapeChar is not null ? new ColorCodeTranslator(o) : null;

    /// <summary>Translates a chunk of received text. A trailing incomplete code is kept for the next chunk.</summary>
    public string Translate(string text)
    {
        if (_pending.Length > 0)
        {
            text = _pending + text;
            _pending = "";
        }
        if (text.IndexOf(_escape) < 0) return text;
        var sb = new StringBuilder(text.Length + 16);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c != _escape)
            {
                sb.Append(c);
                continue;
            }
            if (i + 1 >= text.Length)
            {
                _pending = text[i..];
                break;
            }
            var next = text[i + 1];
            if (next == _escape)
            {
                sb.Append(_escape);
                i++;
            }
            else if (next is 'x' or 'X' && !_codes.ContainsKey(next))
            {
                var digits = 0;
                while (digits < 3 && i + 2 + digits < text.Length && char.IsAsciiDigit(text[i + 2 + digits])) digits++;
                if (digits < 3 && i + 2 + digits >= text.Length)
                {
                    _pending = text[i..];
                    break;
                }
                if (digits == 0)
                {
                    sb.Append(c);
                    continue;
                }
                var n = int.Parse(text.AsSpan(i + 2, digits), NumberStyles.Integer, CultureInfo.InvariantCulture);
                sb.Append("\x1B[38;5;").Append(Math.Min(255, n).ToString(CultureInfo.InvariantCulture)).Append('m');
                i += 1 + digits;
            }
            else if (_codes.TryGetValue(next, out var ansi))
            {
                sb.Append("\x1B[38;5;").Append(ansi.ToString(CultureInfo.InvariantCulture)).Append('m');
                i++;
            }
            else sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>Returns (and forgets) text held back at the end of the last chunk.</summary>
    public string Flush()
    {
        var p = _pending;
        _pending = "";
        return p;
    }
}
