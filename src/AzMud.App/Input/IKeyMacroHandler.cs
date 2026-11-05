using AzMud.App.Session;
using AzMud.Core.Model;

namespace AzMud.App.Input;

/// <summary>
/// Receives every key press in the main window (tunnelling, i.e. before the command line sees it), named in
/// zMUD notation by <see cref="KeyNames"/>. Return <c>true</c> to consume the key.
/// </summary>
public interface IKeyMacroHandler
{
    bool HandleKey(string keyName);
}

/// <summary>
/// Default handler: runs enabled <see cref="Macro"/> settings of the current session's profile, then falls back
/// to zMUD's built-in keypad navigation (KEY_PAD8 = north, ...), which is submitted like typed input, so it goes through
/// the session's command processor (aliases, the mapper's movement tracking).
/// </summary>
/// <remarks>
/// <see cref="Macro.Options"/> follow cMUD ("Editing Macros", <c>#KEY</c>):
/// <list type="bullet">
/// <item><b>Send</b>: the script is executed (sent to the MUD).</item>
/// <item><b>Append</b>: the script text is appended to the command line (usually without Send).</item>
/// <item><b>Daisy chain</b>: when the command line ends with a space, the script text is appended to it and the whole
/// line is sent (F5 = <c>go </c>, then a chained KEY_PAD8 = <c>north</c> sends <c>go north</c>). Otherwise the macro
/// behaves as its Send/Append options say.</item>
/// </list>
/// Without a command line (<paramref name="commandLine"/> null) Append and Daisy chain are ignored.
/// </remarks>
public sealed class ProfileKeyMacroHandler(Func<IMudSession?> session, Func<bool> keypadNavigation, ICommandLineText? commandLine = null)
    : IKeyMacroHandler
{
    private static readonly Dictionary<string, string> KeypadDirections = new(StringComparer.OrdinalIgnoreCase)
    {
        ["KEY_PAD8"] = "north",
        ["KEY_PAD2"] = "south",
        ["KEY_PAD4"] = "west",
        ["KEY_PAD6"] = "east",
        ["KEY_PAD7"] = "northwest",
        ["KEY_PAD9"] = "northeast",
        ["KEY_PAD1"] = "southwest",
        ["KEY_PAD3"] = "southeast",
        ["KEY_PAD-"] = "up",
        ["KEY_PAD+"] = "down",
        ["KEY_PAD5"] = "look",
    };

    private Profile? _cachedFor;
    private Dictionary<string, Macro>? _macros;

    /// <summary>Drops the macro lookup cache; call when settings change.</summary>
    public void Invalidate() => _macros = null;

    /// <summary>
    /// cMUD's "Allow any key to be a macro" (<c>AnyMacro</c>, off by default): macros on the keys that type text run too.
    /// Off, those keys always type (help, "Macros": "You can also actually assign macros to normal text characters by
    /// enabling the 'allow any key' option").
    /// </summary>
    public bool AllowAnyKey { get; set; }

    /// <summary>
    /// A key that types text: a letter, digit, punctuation or Space, alone or with Shift (not the keypad, which has its
    /// own names, nor Enter, Tab, the arrows and the other editing keys).
    /// </summary>
    internal static bool IsTypingKey(string keyName)
    {
        var key = CanonicalKey(keyName);
        if (key.StartsWith("SHIFT-", StringComparison.Ordinal)) key = key[6..];
        return key == "SPACE" || (key.Length == 1 && !char.IsControl(key[0]));
    }

    public bool HandleKey(string keyName)
    {
        if (session() is not { } s) return false;
        if (!AllowAnyKey && IsTypingKey(keyName)) return false; // keypad navigation has no typing keys either

        if (_macros is null || !ReferenceEquals(_cachedFor, s.Profile))
        {
            _cachedFor = s.Profile;
            _macros = new Dictionary<string, Macro>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in s.Profile.Active<Macro>())
                _macros.TryAdd(CanonicalKey(m.Key), m); // first by priority wins
        }

        if (_macros.TryGetValue(CanonicalKey(keyName), out var macro))
        {
            RunMacro(s, macro);
            return true;
        }

        if (keypadNavigation() && KeypadDirections.TryGetValue(keyName, out var dir))
        {
            s.SubmitInput(dir);
            return true;
        }
        return false;
    }

    /// <summary>
    /// The key name macros are matched by. cMUD packages name the keypad keys <c>KEY0</c>..<c>KEY9</c>, <c>ADD</c>,
    /// <c>SUB</c>, <c>MUL</c>, <c>DIV</c> and <c>DEC</c> (AzMud.Import keeps them); the key capture writes
    /// <c>KEY_PAD8</c>, <c>KEY_PAD+</c>... Both mean the same key, with any modifiers in front.
    /// </summary>
    internal static string CanonicalKey(string name)
    {
        if (name.Length < 2) return name.ToUpperInvariant();
        var at = name.LastIndexOf('-', name.Length - 2 < 0 ? 0 : name.Length - 2);
        var prefix = at >= 0 && name.Length > at + 1 ? name[..(at + 1)] : "";
        var key = name[prefix.Length..].ToUpperInvariant();
        // The modifiers in one order (cMUD writes SHIFT-CTRL-UP as readily as CTRL-SHIFT-UP): KeyNames' order.
        prefix = CanonicalModifiers(prefix);
        key = key switch
        {
            ['K', 'E', 'Y', var d] when char.IsAsciiDigit(d) => "KEY_PAD" + d,
            "ADD" => "KEY_PAD+",
            "SUB" => "KEY_PAD-",
            "MUL" => "KEY_PAD*",
            "DIV" => "KEY_PAD/",
            "DEC" => "KEY_PAD.",
            _ => key,
        };
        return prefix.ToUpperInvariant() + key;
    }

    private static string CanonicalModifiers(string prefix)
    {
        if (prefix.Length == 0) return "";
        var parts = prefix.ToUpperInvariant().Split('-', StringSplitOptions.RemoveEmptyEntries);
        bool Has(params string[] names) => parts.Any(p => names.Contains(p));
        var known = new[] { "CTRL", "CONTROL", "CTL", "ALT", "OPTION", "SHIFT", "META", "CMD", "COMMAND", "WIN" };
        if (parts.Any(p => !known.Contains(p))) return prefix.ToUpperInvariant(); // not modifiers: leave it as it is
        return (Has("CTRL", "CONTROL", "CTL") ? "CTRL-" : "") + (Has("ALT", "OPTION") ? "ALT-" : "") + (Has("SHIFT") ? "SHIFT-" : "")
               + (Has("META", "CMD", "COMMAND", "WIN") ? "META-" : "");
    }

    /// <summary>The active session has an enabled macro on <paramref name="keyName"/> (zMUD notation, any modifier order).</summary>
    public bool HasMacro(string keyName)
    {
        if (session() is not { } s) return false;
        var key = CanonicalKey(keyName);
        return s.Profile.Active<Macro>().Any(m => CanonicalKey(m.Key) == key);
    }

    /// <summary>
    /// The keys macOS takes before any app sees them, with where to free them. azMUD can't win these: Mission Control's
    /// Control-arrows, Show Desktop's F11, and the F-keys while they are brightness/volume keys.
    /// </summary>
    private static readonly (string Key, string Where)[] MacOSReserved =
    [
        ("CTRL-UP", "Mission Control"), ("CTRL-DOWN", "Application windows"), ("CTRL-LEFT", "Move left a space"),
        ("CTRL-RIGHT", "Move right a space"), ("F11", "Show Desktop"), ("CTRL-F2", "Move focus to the menu bar"),
        ("CTRL-F3", "Move focus to the Dock"),
    ];

    /// <summary>
    /// A note for macros on keys macOS reserves (System Settings › Keyboard › Keyboard Shortcuts), or null when none are.
    /// Plain F-keys also need "Use F1, F2, etc. keys as standard function keys".
    /// </summary>
    internal static string? MacOSReservedNotice(IEnumerable<string> macroKeys)
    {
        var keys = macroKeys.Select(CanonicalKey).ToHashSet();
        var taken = MacOSReserved.Where(r => keys.Contains(r.Key)).Select(r => $"{r.Key} ({r.Where})").ToList();
        var fKeys = keys.Any(k => k is ['F', _, ..] && int.TryParse(k[1..], out var n) && n is >= 1 and <= 12);
        if (taken.Count == 0 && !fKeys) return null;
        var lines = new List<string>();
        if (taken.Count > 0)
            lines.Add($"macOS keeps these macro keys for itself: {string.Join(", ", taken)}. " +
                      "Turn those shortcuts off in System Settings › Keyboard › Keyboard Shortcuts for the macros to run.");
        if (fKeys)
            lines.Add("Macros on F1–F12 need \"Use F1, F2, etc. keys as standard function keys\" " +
                      "(System Settings › Keyboard › Keyboard Shortcuts › Function Keys), or hold fn.");
        return string.Join("\n", lines);
    }

    /// <summary>The keys of the active session's enabled macros, canonical (zMUD notation).</summary>
    public IReadOnlyList<string> MacroKeys() =>
        session() is { } s ? s.Profile.Active<Macro>().Select(m => CanonicalKey(m.Key)).Distinct().ToList() : [];

    private void RunMacro(IMudSession s, Macro macro)
    {
        var line = commandLine?.Text ?? "";
        if (commandLine is not null && macro.Has(MacroOptions.DaisyChain) && line.Length > 0 && line.EndsWith(' '))
        {
            commandLine.SubmitText(line + macro.Script);
            return;
        }
        if (commandLine is not null && macro.Has(MacroOptions.Append)) commandLine.SetText(line + macro.Script);
        if (macro.Has(MacroOptions.Send)) s.RunScript(macro.Script, macro.Language);
    }
}
