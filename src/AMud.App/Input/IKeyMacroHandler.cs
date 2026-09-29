using AMud.App.Session;
using AMud.Core.Model;

namespace AMud.App.Input;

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
/// to zMUD's built-in keypad navigation (KEY_PAD8 = north, ...).
/// </summary>
public sealed class ProfileKeyMacroHandler(Func<IMudSession?> session, Func<bool> keypadNavigation) : IKeyMacroHandler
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

    public bool HandleKey(string keyName)
    {
        if (session() is not { } s) return false;

        if (_macros is null || !ReferenceEquals(_cachedFor, s.Profile))
        {
            _cachedFor = s.Profile;
            _macros = new Dictionary<string, Macro>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in s.Profile.Active<Macro>())
                _macros.TryAdd(m.Key, m); // first by priority wins
        }

        if (_macros.TryGetValue(keyName, out var macro))
        {
            s.RunScript(macro.Script, macro.Language);
            return true;
        }

        if (keypadNavigation() && KeypadDirections.TryGetValue(keyName, out var dir))
        {
            s.SubmitInput(dir);
            return true;
        }
        return false;
    }
}
