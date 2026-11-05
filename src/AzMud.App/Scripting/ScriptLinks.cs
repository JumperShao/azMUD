using AzMud.App.Services;
using AzMud.Core.Model;
using AzMud.ZScript.Syntax;

namespace AzMud.App.Scripting;

/// <summary>
/// A name in a script that is one of the session's settings (cMUD's variable and alias links): where it is in the text,
/// the setting, and the tooltip (a variable's value, the start of an alias's or function's script).
/// </summary>
/// <param name="Start">Where the name starts (with its <c>@</c>).</param>
/// <param name="Length">Its length.</param>
public sealed record ScriptLink(int Start, int Length, SettingItem Target, string Tip);

public sealed partial class ScriptAssistance
{
    /// <summary>
    /// Opens a setting in the package editor (⌘-click, or F12, on a link): true when it was shown. Null: links show their
    /// tooltip but go nowhere.
    /// </summary>
    public Func<SettingItem, bool>? OpenSetting { get; init; }

    /// <summary>Opens <paramref name="link"/>'s setting; false when there is nowhere to open it or it is gone.</summary>
    public bool FollowLink(ScriptLink link) => OpenSetting?.Invoke(link.Target) ?? false;

    /// <summary>
    /// The setting named at <paramref name="offset"/> (the character there, or the word the offset is in), or null. In
    /// zScript: <c>@name</c> is the session's variable (a user function when a <c>(</c> follows, or when there is no
    /// variable of that name); the first word of a statement is an alias; and a bare name where a command takes a
    /// variable (<c>#ADD hp 1</c>), a class (<c>#T+ Combat</c>), an alias (<c>#UNALIAS kill</c>), a function or an event
    /// (<c>#RAISE onLevel</c>) is that setting. In Lua: <c>zs.var.name</c>. Only settings that exist are links.
    /// </summary>
    public ScriptLink? LinkAt(string text, int offset, ScriptLanguage language)
    {
        if (_profile() is not { } profile || text.Length == 0) return null;
        offset = Math.Clamp(offset, 0, text.Length);
        var start = offset;
        while (start > 0 && IsWordChar(text[start - 1])) start--;
        var end = offset;
        while (end < text.Length && IsWordChar(text[end])) end++;
        if (end == start || char.IsDigit(text[start])) return null;
        var name = text[start..end];
        return language == ScriptLanguage.Lua ? LuaLink(profile, text, start, end, name) : ZScriptLink(profile, text, start, end, name);
    }

    private ScriptLink? ZScriptLink(Profile profile, string text, int start, int end, string name)
    {
        var syntax = Syntax;
        var sigil = start > 0 ? text[start - 1] : '\0';
        if (sigil == syntax.VariableChar)
        {
            // @var and @func(...): as cMUD, expanded in quoted text too, so they are links there as well.
            var call = end < text.Length && text[end] == '(';
            SettingItem? target = call
                ? (SettingItem?)FindFunction(profile, name) ?? profile.FindVariable(name)
                : (SettingItem?)profile.FindVariable(name) ?? FindFunction(profile, name);
            return target is null ? null : new ScriptLink(start - 1, end - start + 1, target, TipFor(target, syntax.VariableChar));
        }
        if (sigil == syntax.CommandChar || sigil == syntax.FunctionChar || sigil == syntax.ParamChar || sigil == '$' || sigil == '.') return null;
        var mask = ScriptText.CodeMask(text, ScriptLanguage.ZScript);
        if (!mask[start]) return null; // in a string or a comment

        SettingItem? found = null;
        if (IsStatementStart(text, start, syntax.SeparatorChar))
            found = profile.All<Alias>().FirstOrDefault(a => !a.IsRegex && string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
        else if (CommandSignature(text, start, mask) is { Argument: >= 0 } hint && hint.Argument < hint.Parameters.Count)
        {
            var command = hint.Name.TrimStart(syntax.CommandChar).ToUpperInvariant();
            var kind = Enum.TryParse<ParamKind>(hint.Parameters[hint.Argument].Split(' ')[0], out var k) ? k : ParamKind.None;
            found = (kind, command, hint.Argument) switch
            {
                (ParamKind.VarName, _, _) => profile.FindVariable(name),
                (ParamKind.ClassName, _, _) => profile.FindClassByName(name),
                (_, "ALIAS" or "UNALIAS", 0) => profile.All<Alias>().FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase)),
                (_, "FUNCTION" or "UNFUNCTION", 0) => FindFunction(profile, name),
                (_, "EVENT" or "RAISE" or "UNEVENT" or "RAISEEVENT", 0) =>
                    profile.All<EventSetting>().FirstOrDefault(e => string.Equals(e.EventName, name, StringComparison.OrdinalIgnoreCase)),
                _ => null,
            };
        }
        return found is null ? null : new ScriptLink(start, end - start, found, TipFor(found, syntax.VariableChar));
    }

    private static ScriptLink? LuaLink(Profile profile, string text, int start, int end, string name)
    {
        const string prefix = "zs.var.";
        if (start < prefix.Length || !text.AsSpan(start - prefix.Length, prefix.Length).Equals(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        if (ScriptText.IsInCommentOrString(text, start, ScriptLanguage.Lua)) return null;
        return profile.FindVariable(name) is { } v ? new ScriptLink(start - prefix.Length, end - start + prefix.Length, v, TipFor(v, '@')) : null;
    }

    private static FunctionSetting? FindFunction(Profile profile, string name) =>
        profile.All<FunctionSetting>().FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>At the start of a statement: after nothing, a new line, the separator or an opening brace (spaces between).</summary>
    private static bool IsStatementStart(string text, int start, char separator)
    {
        var i = start - 1;
        while (i >= 0 && text[i] is ' ' or '\t') i--;
        return i < 0 || text[i] == '\n' || text[i] == '\r' || text[i] == separator || text[i] == '{';
    }

    /// <summary>The tooltip of a link: what the setting is and holds, and how to open it.</summary>
    internal static string TipFor(SettingItem item, char variableChar = '@')
    {
        var what = item switch
        {
            Variable v => v.Value.Length == 0 ? $"{variableChar}{v.Name} (empty)" : $"{variableChar}{v.Name} = {Preview(v.Value, 300)}",
            FunctionSetting f => $"Function {variableChar}{f.Name}({string.Join(", ", f.Parameters)})\n{Preview(f.Script, 120)}",
            Alias a => $"Alias {a.Name}{(a.Parameters.Count > 0 ? " $" + string.Join(" $", a.Parameters) : "")}\n{Preview(a.Script, 120)}",
            EventSetting e => $"Event {e.EventName}\n{Preview(e.Script, 120)}",
            ClassFolder c => $"Class {c.ClassPathOf()}{(c.Enabled ? "" : " (disabled)")}",
            _ => item.Name,
        };
        if (item is not ClassFolder && item.Parent is { IsRoot: false } parent) what += $"\nin class {parent.ClassPathOf()}";
        if (!item.IsEffectivelyEnabled && item is not ClassFolder) what += " (disabled)";
        return what + $"\n{(PlatformInfo.IsMacOS ? "⌘-click" : "Ctrl+click")} (or F12) to edit it";
    }

    private static string Preview(string value, int max)
    {
        var v = value.ReplaceLineEndings(" ⏎ ").Trim();
        return v.Length > max ? v[..(max - 1)] + "…" : v;
    }
}

internal static class ClassPathExtensions
{
    /// <summary>The class's path from the top (<c>Combat/Spells</c>).</summary>
    public static string ClassPathOf(this ClassFolder folder)
    {
        var parts = new List<string>();
        for (var c = folder; c is { IsRoot: false }; c = c.Parent) parts.Add(c.Name);
        parts.Reverse();
        return string.Join("/", parts);
    }
}
