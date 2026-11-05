using System.Text;
using AzMud.App.Services;
using AzMud.Core.Model;
using AzMud.Import.Text;
using AzMud.ZScript;
using AzMud.ZScript.Syntax;

namespace AzMud.App.ViewModels;

/// <summary>What kind of problem a <see cref="ScriptProblem"/> is.</summary>
public enum ScriptProblemKind
{
    /// <summary>A syntax error (the parser recovers; the rest of the script still runs), or a pattern that does not compile.</summary>
    Error,

    /// <summary>Something that looks wrong (an unknown command or function...).</summary>
    Warning,

    /// <summary>zMUD syntax that cMUD reads differently (<c>@var = value</c>, <c>[expr]</c>, <c>%%1</c>, a zMUD special alias...).</summary>
    ZMud,
}

/// <summary>
/// A problem in a setting's script or pattern (cMUD's syntax check and Compatibility Report): where it is (the setting,
/// which of its scripts, the 1-based line and column and the 0-based offset) and what it is.
/// </summary>
/// <param name="Setting">The setting, or null for the command line.</param>
/// <param name="Field">Which text: <c>script</c>, <c>pattern</c>, <c>OnEnable</c>, <c>OnDisable</c>, <c>off script</c>, <c>state 2 script</c>...</param>
public sealed record ScriptProblem(SettingItem? Setting, string Field, ScriptProblemKind Kind, string Message, int Line = 1, int Column = 1, int Offset = 0)
{
    /// <summary>The setting as the report names it: <c>alias "kk" (Combat)</c>.</summary>
    public string SettingText => Setting is null ? "command line" : ScriptCheck.Describe(Setting);

    /// <summary>Where in the setting: <c>script, line 2, col 5</c>.</summary>
    public string Where => Kind == ScriptProblemKind.ZMud && Line == 1 && Column == 1 ? Field : $"{Field}, line {Line}, col {Column}";

    public string KindText => Kind switch
    {
        ScriptProblemKind.Error => "error",
        ScriptProblemKind.Warning => "warning",
        _ => "zMUD",
    };

    public override string ToString() => $"{SettingText}: {Where}: {KindText}: {Message}";
}

/// <summary>
/// cMUD's syntax checker (Ctrl-K) and its package-wide Compatibility Report: every script and pattern parsed with
/// AzMud.ZScript's parser (<see cref="ScriptParser"/>, errors and warnings with their positions), Lua checked by the Lua
/// compiler, trigger patterns compiled by the pattern compiler, and zScript checked for zMUD-only constructs with
/// AzMud.Import's zMUD-source detection (<see cref="ZMudSourceDetector.DetectScript"/>, the conversions of cMUD's "Changes
/// for zMUD users") and zMUD's special aliases.
/// </summary>
public static class ScriptCheck
{
    /// <summary>The problems of one script (the command line with the session's characters, or an editor's text).</summary>
    public static IReadOnlyList<ScriptProblem> CheckScript(string? script, ScriptLanguage language = ScriptLanguage.ZScript,
        SyntaxChars? chars = null, bool zmudOperators = false, SettingItem? setting = null, string field = "script", bool inputTrigger = false)
    {
        var problems = new List<ScriptProblem>();
        AddScript(problems, setting, field, script, language, chars, zmudOperators, inputTrigger);
        return problems;
    }

    /// <summary>
    /// The problems of every setting of <paramref name="profile"/> (its own and its loaded packages'), in tree order. Settings
    /// are parsed as the engine parses them: with the default special characters and the profile's zMUD compatibility.
    /// </summary>
    public static IReadOnlyList<ScriptProblem> CheckProfile(Profile profile)
    {
        var zmud = ZScriptEngine.IsZMudCompatible(profile);
        var problems = new List<ScriptProblem>();
        foreach (var item in profile.Root.Descendants()) Check(problems, item, zmud);
        return problems;
    }

    /// <summary>The problems of one setting (all its scripts and patterns).</summary>
    public static IReadOnlyList<ScriptProblem> CheckSetting(SettingItem item, bool zmudOperators = false)
    {
        var problems = new List<ScriptProblem>();
        Check(problems, item, zmudOperators);
        return problems;
    }

    /// <summary>How many settings <see cref="CheckProfile"/> looks at (those with a script or a pattern).</summary>
    public static int CountChecked(Profile profile) => profile.Root.Descendants().Count(HasCode);

    private static bool HasCode(SettingItem item) => item switch
    {
        ScriptedSetting s => s.Script.Trim().Length > 0 || item is Trigger { Pattern.Length: > 0 } || item is Button { OffScript.Length: > 0 },
        ClassFolder f => f.OnEnableScript.Trim().Length > 0 || f.OnDisableScript.Trim().Length > 0,
        _ => false,
    };

    private static void Check(List<ScriptProblem> problems, SettingItem item, bool zmud)
    {
        switch (item)
        {
            case Trigger t:
                AddPattern(problems, t, "pattern", t.TriggerType, t.Pattern, t.PatternType, t.Has(TriggerFlags.Verbatim));
                AddScript(problems, t, "script", t.Script, t.Language, null, zmud, t.IsInputTrigger);
                for (var i = 0; i < t.Conditions.Count; i++)
                {
                    var c = t.Conditions[i];
                    AddPattern(problems, t, $"state {i + 1} pattern", c.ConditionType, c.Pattern, c.PatternType, false);
                    AddScript(problems, t, $"state {i + 1} script", c.Script, c.Language, null, zmud, false);
                }
                break;
            case Alias a:
                AddScript(problems, a, "script", a.Script, a.Language, null, zmud, false);
                if (ZMudSourceDetector.SpecialAliasEvent(a.Name) is { } eventName)
                    problems.Add(new ScriptProblem(a, "name", ScriptProblemKind.ZMud,
                        $"\"{a.Name}\" is one of zMUD's special aliases; cMUD does not run it by itself. Use an {eventName} event handler instead."));
                break;
            case Button b:
                AddScript(problems, b, "script", b.Script, b.Language, null, zmud, false);
                AddScript(problems, b, "off script", b.OffScript, b.Language, null, zmud, false);
                break;
            case ScriptedSetting s:
                AddScript(problems, s, "script", s.Script, s.Language, null, zmud, false);
                break;
            case ClassFolder f:
                AddScript(problems, f, "OnEnable", f.OnEnableScript, f.ScriptLanguage, null, zmud, false);
                AddScript(problems, f, "OnDisable", f.OnDisableScript, f.ScriptLanguage, null, zmud, false);
                break;
        }
    }

    private static void AddScript(List<ScriptProblem> problems, SettingItem? setting, string field, string? script, ScriptLanguage language,
        SyntaxChars? chars, bool zmudOperators, bool inputTrigger)
    {
        if (string.IsNullOrWhiteSpace(script)) return;
        if (language == ScriptLanguage.Lua)
        {
            if (LuaSyntax.Check(script) is { } error)
            {
                var offset = OffsetOfLine(script, error.Line);
                problems.Add(new ScriptProblem(setting, field, ScriptProblemKind.Error, error.Message, error.Line, 1, offset));
            }
            return;
        }
        var parsed = ScriptParser.Parse(script, chars, zmudOperators);
        foreach (var d in parsed.Diagnostics)
            problems.Add(new ScriptProblem(setting, field, d.Severity == DiagnosticSeverity.Error ? ScriptProblemKind.Error : ScriptProblemKind.Warning,
                d.Message, d.Line, d.Column, d.Offset));
        foreach (var message in ZMudSourceDetector.DetectScript(script, inputTrigger).Evidence)
            problems.Add(new ScriptProblem(setting, field, ScriptProblemKind.ZMud, message));
    }

    private static void AddPattern(List<ScriptProblem> problems, SettingItem setting, string field, TriggerConditionType type, string pattern,
        TriggerPatternType patternType, bool verbatim)
    {
        if (pattern.Length == 0 || type is not (TriggerConditionType.Pattern or TriggerConditionType.CommandInput or TriggerConditionType.LoopPattern
                or TriggerConditionType.WithinLines or TriggerConditionType.NextLine or TriggerConditionType.Duration)) return;
        var (_, error) = ScriptAnalysis.CompilePattern(pattern, patternType == TriggerPatternType.Regex, verbatim);
        if (error is not null) problems.Add(new ScriptProblem(setting, field, ScriptProblemKind.Error, error));
    }

    private static int OffsetOfLine(string text, int line)
    {
        var offset = 0;
        for (var l = 1; l < line && offset < text.Length; l++)
        {
            var next = text.IndexOf('\n', offset);
            if (next < 0) break;
            offset = next + 1;
        }
        return offset;
    }

    /// <summary>A setting as the report names it: <c>alias "kk" (Combat)</c>, <c>trigger "^You are hungry"</c>, <c>class Combat</c>.</summary>
    public static string Describe(SettingItem item)
    {
        var name = item switch
        {
            Trigger t => t.Name.Length > 0 ? t.Name : t.Pattern,
            Macro m => m.Key,
            Alarm a => a.Name.Length > 0 ? a.Name : a.TimeSpec,
            Button b => b.Caption.Length > 0 ? b.Caption : b.Name,
            EventSetting e => e.EventName.Length > 0 ? e.EventName : e.Name,
            AzMud.Core.Model.MenuItem m => m.Caption.Length > 0 ? m.Caption : m.Name,
            _ => item.Name,
        };
        if (name.Length > 48) name = name[..45] + "…";
        var kind = item.Kind switch
        {
            SettingKind.Event => "event",
            SettingKind.Function => "function",
            SettingKind.Menu => "menu item",
            var k => k.ToString().ToLowerInvariant(),
        };
        var path = item.Parent is { IsRoot: false } parent ? parent.FullPath : "";
        return $"{kind} \"{name}\"" + (path.Length > 0 ? $" ({path})" : "");
    }

    /// <summary>The report as text (to copy or save): a summary, then the problems grouped by kind.</summary>
    public static string ToText(string title, IReadOnlyList<ScriptProblem> problems, int settingsChecked)
    {
        var sb = new StringBuilder();
        sb.AppendLine(title);
        sb.AppendLine(Summary(problems, settingsChecked));
        foreach (var (kind, heading) in new[]
                 {
                     (ScriptProblemKind.Error, "Errors"), (ScriptProblemKind.ZMud, "zMUD syntax (may behave differently in cMUD and azMUD)"),
                     (ScriptProblemKind.Warning, "Warnings"),
                 })
        {
            var items = problems.Where(p => p.Kind == kind).ToList();
            if (items.Count == 0) continue;
            sb.AppendLine();
            sb.Append(heading).Append(" (").Append(items.Count).AppendLine(")");
            foreach (var p in items) sb.Append("  ").Append(p.SettingText).Append(": ").Append(p.Where).Append(": ").AppendLine(p.Message);
        }
        return sb.ToString();
    }

    /// <summary>One line: how many settings were checked and what was found.</summary>
    public static string Summary(IReadOnlyList<ScriptProblem> problems, int settingsChecked)
    {
        var settings = settingsChecked == 1 ? "1 setting" : $"{settingsChecked} settings";
        if (problems.Count == 0) return $"{settings} checked: no problems found.";
        int Count(ScriptProblemKind k) => problems.Count(p => p.Kind == k);
        var parts = new List<string>();
        if (Count(ScriptProblemKind.Error) is var e and > 0) parts.Add(e == 1 ? "1 error" : $"{e} errors");
        if (Count(ScriptProblemKind.ZMud) is var z and > 0) parts.Add(z == 1 ? "1 zMUD construct" : $"{z} zMUD constructs");
        if (Count(ScriptProblemKind.Warning) is var w and > 0) parts.Add(w == 1 ? "1 warning" : $"{w} warnings");
        var affected = problems.Select(p => p.Setting).Distinct().Count();
        return $"{settings} checked: {string.Join(", ", parts)} in {(affected == 1 ? "1 setting" : $"{affected} settings")}.";
    }

    /// <summary>One line for a status bar after Ctrl-K: "Syntax OK", or the first problem and the counts.</summary>
    public static string StatusLine(IReadOnlyList<ScriptProblem> problems)
    {
        if (problems.Count == 0) return "Syntax check: no problems found.";
        var first = problems.OrderBy(p => p.Kind).ThenBy(p => p.Offset).First();
        var more = problems.Count > 1 ? $" (and {problems.Count - 1} more)" : "";
        var where = first.Kind == ScriptProblemKind.ZMud && first.Line == 1 && first.Column == 1 ? "" : $"line {first.Line}, col {first.Column}: ";
        return $"Syntax check: {where}{first.KindText}: {first.Message}{more}";
    }
}

/// <summary>Converters for the report's kind badges.</summary>
public static class ScriptProblemConverters
{
    public static Avalonia.Data.Converters.IValueConverter IsError { get; } =
        new Avalonia.Data.Converters.FuncValueConverter<ScriptProblemKind, bool>(k => k == ScriptProblemKind.Error);

    public static Avalonia.Data.Converters.IValueConverter IsZMud { get; } =
        new Avalonia.Data.Converters.FuncValueConverter<ScriptProblemKind, bool>(k => k == ScriptProblemKind.ZMud);
}
