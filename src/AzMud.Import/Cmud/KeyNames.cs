namespace AzMud.Import.Cmud;

/// <summary>Modifier keys of a zMUD/cMUD key name.</summary>
[Flags]
public enum KeyModifiers
{
    /// <summary>No modifier.</summary>
    None = 0,
    /// <summary>SHIFT- (Delphi TShortCut 0x2000).</summary>
    Shift = 0x2000,
    /// <summary>CTRL- (Delphi TShortCut 0x4000).</summary>
    Ctrl = 0x4000,
    /// <summary>ALT- (Delphi TShortCut 0x8000).</summary>
    Alt = 0x8000,
}

/// <summary>
/// Converts between zMUD/cMUD key names (<c>F1</c>, <c>KEY8</c>, <c>CTRL-ALT-F1</c>, <c>ADD</c>) and the value cMUD stores in a
/// macro's <c>subkind</c>: the Windows virtual-key code (VERIFIED for unmodified keys) plus Delphi <c>TShortCut</c>
/// modifier bits (INFERRED). The key name is the portable form.
/// </summary>
public static class KeyNames
{
    private static readonly Dictionary<string, int> NameToVk = BuildNames();
    private static readonly Dictionary<int, string> VkToName = NameToVk
        .GroupBy(kv => kv.Value).ToDictionary(g => g.Key, g => g.First().Key);

    private static Dictionary<string, int> BuildNames()
    {
        var d = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 1; i <= 24; i++) d[$"F{i}"] = 111 + i;
        for (var i = 0; i <= 9; i++) d[$"KEY{i}"] = 96 + i;
        for (var c = 'A'; c <= 'Z'; c++) d[c.ToString()] = c;
        for (var c = '0'; c <= '9'; c++) d[c.ToString()] = c;
        d["MUL"] = 106; d["ADD"] = 107; d["SEP"] = 108; d["SUB"] = 109; d["DEC"] = 110; d["DIV"] = 111;
        d["BKSP"] = 8; d["TAB"] = 9; d["CLEAR"] = 12; d["ENTER"] = 13; d["PAUSE"] = 19; d["ESC"] = 27; d["SPACE"] = 32;
        d["PGUP"] = 33; d["PGDN"] = 34; d["END"] = 35; d["HOME"] = 36;
        d["LEFT"] = 37; d["UP"] = 38; d["RIGHT"] = 39; d["DOWN"] = 40; d["INS"] = 45; d["DEL"] = 46;
        // Aliases accepted on input only (first registration wins for output).
        d.TryAdd("BACKSPACE", 8); d.TryAdd("RETURN", 13); d.TryAdd("ESCAPE", 27); d.TryAdd("PAGEUP", 33);
        d.TryAdd("PAGEDOWN", 34); d.TryAdd("INSERT", 45); d.TryAdd("DELETE", 46);
        return d;
    }

    /// <summary>Parses a key name into a virtual-key code and modifiers.</summary>
    public static bool TryParse(string? name, out int virtualKey, out KeyModifiers modifiers)
    {
        virtualKey = 0;
        modifiers = KeyModifiers.None;
        if (string.IsNullOrWhiteSpace(name)) return false;
        var rest = name.Trim();
        while (true)
        {
            if (TryStrip(ref rest, "CTRL-")) modifiers |= KeyModifiers.Ctrl;
            else if (TryStrip(ref rest, "ALT-")) modifiers |= KeyModifiers.Alt;
            else if (TryStrip(ref rest, "SHIFT-")) modifiers |= KeyModifiers.Shift;
            else break;
        }
        return NameToVk.TryGetValue(rest, out virtualKey);
    }

    private static bool TryStrip(ref string s, string prefix)
    {
        if (s.Length <= prefix.Length || !s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        s = s[prefix.Length..];
        return true;
    }

    /// <summary>The pkg <c>subkind</c> value for a key name, or null if the name is not recognised.</summary>
    public static int? ToShortcut(string? name) =>
        TryParse(name, out var vk, out var mods) ? vk | (int)mods : null;

    /// <summary>The canonical key name for a pkg <c>subkind</c> value, or null if the key code is unknown.</summary>
    public static string? FromShortcut(long shortcut)
    {
        var vk = (int)(shortcut & 0xFF);
        if (!VkToName.TryGetValue(vk, out var key)) return null;
        var prefix = "";
        if ((shortcut & (int)KeyModifiers.Ctrl) != 0) prefix += "CTRL-";
        if ((shortcut & (int)KeyModifiers.Alt) != 0) prefix += "ALT-";
        if ((shortcut & (int)KeyModifiers.Shift) != 0) prefix += "SHIFT-";
        return prefix + key;
    }
}
