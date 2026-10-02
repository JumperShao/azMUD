using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AMud.App.ViewModels;
using AMud.Core.Model;

namespace AMud.App.Claude;

/// <summary>One setting as Claude proposed it (an item of <c>propose_settings</c>'s <c>settings</c>).</summary>
public sealed record ClaudeProposal
{
    public string Kind { get; init; } = "";
    public string? Name { get; init; }
    public string? Pattern { get; init; }
    public string? Script { get; init; }
    public string? Language { get; init; }
    public string? Class { get; init; }
    public string? Value { get; init; }
    public string? Caption { get; init; }
    public IReadOnlyList<string> Parameters { get; init; } = [];
    public JsonObject? Options { get; init; }
    public string Explanation { get; init; } = "";
}

/// <summary>A proposal turned into a setting: the setting (not in any profile yet), the class it goes in, and what to know.</summary>
/// <param name="ClassPath">The class path ("" = the top level).</param>
public sealed record ProposedSetting(ClaudeProposal Source, SettingItem Item, string ClassPath, IReadOnlyList<string> Warnings);

/// <summary>What <see cref="ClaudeProposals.Validate"/> made of a <c>propose_settings</c> call.</summary>
public sealed record ProposalResult(IReadOnlyList<ProposedSetting> Settings, IReadOnlyList<string> Errors, string? Summary)
{
    public bool IsValid => Errors.Count == 0 && Settings.Count > 0;
}

/// <summary>
/// Turns Claude's proposals into aMUD settings, checked as the package editor's Check Syntax checks them: every script with
/// the real zScript parser (or the Lua compiler) and every pattern with the real pattern compiler. A proposal that is not
/// a valid setting (a missing name or pattern, an unknown kind, a script or pattern with an error) is an error: the tool
/// sends the errors back to Claude to fix. A duplicate of an existing setting or a zMUD-only construct is a warning, shown
/// to the user with the setting.
/// </summary>
public static partial class ClaudeProposals
{
    /// <summary>The kinds Claude may propose, as <c>propose_settings</c> names them.</summary>
    public static readonly string[] Kinds = ["alias", "trigger", "macro", "variable", "event", "function", "button", "alarm"];

    /// <summary>The most settings one proposal may hold.</summary>
    public const int MaxSettings = 50;

    /// <summary>Reads and checks the arguments of a <c>propose_settings</c> call.</summary>
    public static ProposalResult Validate(JsonNode? arguments, ClaudeContextSnapshot context)
    {
        var errors = new List<string>();
        var settings = new List<ProposedSetting>();
        var summary = Text(arguments?["summary"]);
        if (arguments?["settings"] is not JsonArray array)
            return new ProposalResult([], ["\"settings\" must be an array of settings."], summary);
        if (array.Count == 0) return new ProposalResult([], ["\"settings\" is empty: propose at least one setting."], summary);
        if (array.Count > MaxSettings) return new ProposalResult([], [$"At most {MaxSettings} settings at once."], summary);
        for (var i = 0; i < array.Count; i++)
        {
            if (array[i] is not JsonObject obj)
            {
                errors.Add($"settings[{i}]: must be an object.");
                continue;
            }
            var proposal = Read(obj);
            var (item, classPath, problems, warnings) = Convert(proposal, context);
            var label = $"settings[{i}] ({proposal.Kind} {Quote(proposal.Name ?? proposal.Pattern ?? proposal.Caption)})";
            errors.AddRange(problems.Select(p => $"{label}: {p}"));
            if (item is not null && problems.Count == 0) settings.Add(new ProposedSetting(proposal, item, classPath, warnings));
        }
        return new ProposalResult(errors.Count == 0 ? settings : [], errors, summary);
    }

    private static string Quote(string? s) => s is null ? "" : "\"" + (s.Length > 40 ? s[..40] + "…" : s) + "\"";

    /// <summary>A proposal from its JSON.</summary>
    public static ClaudeProposal Read(JsonObject obj) => new()
    {
        Kind = (Text(obj["kind"]) ?? "").Trim().ToLowerInvariant(),
        Name = Text(obj["name"]),
        Pattern = Text(obj["pattern"]),
        Script = Text(obj["script"]),
        Language = Text(obj["language"]),
        Class = Text(obj["class"]),
        Value = Text(obj["value"]),
        Caption = Text(obj["caption"]),
        Parameters = obj["parameters"] switch
        {
            JsonArray a => a.Select(Text).Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t!.Trim()).ToList(),
            JsonValue v when Text(v) is { } s => s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            _ => [],
        },
        Options = obj["options"] as JsonObject,
        Explanation = Text(obj["explanation"]) ?? "",
    };

    /// <summary>A JSON value as text (strings as they are, numbers and booleans written out); null for none.</summary>
    internal static string? Text(JsonNode? node) => node switch
    {
        null => null,
        JsonValue v when v.GetValueKind() == JsonValueKind.String => v.GetValue<string>(),
        JsonValue v when v.GetValueKind() is JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => v.ToJsonString(),
        _ => null,
    };

    private static bool? Bool(JsonObject? options, string key) => options?[key] switch
    {
        JsonValue v when v.GetValueKind() == JsonValueKind.True => true,
        JsonValue v when v.GetValueKind() == JsonValueKind.False => false,
        JsonValue v when Text(v) is { } s => s.Trim().ToLowerInvariant() is "true" or "1" or "yes" or "on" ? true
            : s.Trim().ToLowerInvariant() is "false" or "0" or "no" or "off" ? false : null,
        _ => null,
    };

    /// <summary>
    /// The setting for <paramref name="p"/>, its class path, the errors that make it unusable and warnings. The class is
    /// the proposal's, else the snapshot's target class.
    /// </summary>
    public static (SettingItem? Item, string ClassPath, List<string> Errors, List<string> Warnings) Convert(ClaudeProposal p, ClaudeContextSnapshot context)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        var classPath = NormaliseClass(p.Class ?? context.TargetClass, errors);
        if (string.IsNullOrWhiteSpace(p.Explanation)) errors.Add("\"explanation\" is required: say in a sentence what it does.");
        var language = p.Language?.Trim().ToLowerInvariant() switch
        {
            null or "" or "zscript" or "cscript" or "zmud" or "cmud" => ScriptLanguage.ZScript,
            "lua" => ScriptLanguage.Lua,
            var other => Fail(errors, $"language \"{other}\" is not one aMUD runs (zscript or lua).", ScriptLanguage.ZScript),
        };
        var name = p.Name?.Trim() ?? "";
        var script = (p.Script ?? "").Replace("\r\n", "\n", StringComparison.Ordinal);
        var o = p.Options;
        SettingItem? item = null;
        switch (p.Kind)
        {
            case "alias":
            {
                var regex = Bool(o, "regex") == true;
                if (name.Length == 0) errors.Add("an alias needs a \"name\" (the command typed).");
                else if (!regex && name.Any(char.IsWhiteSpace)) errors.Add("an alias name cannot contain spaces (the arguments follow it).");
                RequireScript(errors, script);
                var a = new Alias { Name = name, IsRegex = regex, Script = script, Language = language };
                a.Parameters.AddRange(p.Parameters);
                item = a;
                break;
            }
            case "trigger":
            {
                var pattern = p.Pattern ?? "";
                if (pattern.Trim().Length == 0) errors.Add("a trigger needs a \"pattern\".");
                var t = new Trigger { Name = name, Pattern = pattern, Script = script, Language = language };
                if (Bool(o, "regex") == true) t.PatternType = TriggerPatternType.Regex;
                var flags = TriggerFlags.OnLine;
                if (Bool(o, "newline") == false) flags &= ~TriggerFlags.OnLine;
                if (Bool(o, "prompt") == true) flags |= TriggerFlags.OnPrompt;
                if (Bool(o, "case_sensitive") == true || Bool(o, "case") == true) flags |= TriggerFlags.CaseSensitive;
                if (Bool(o, "repeat") == true) flags |= TriggerFlags.RepeatMatches;
                if (Bool(o, "stop") == true) flags |= TriggerFlags.StopFurther;
                if (Bool(o, "verbatim") == true) flags |= TriggerFlags.Verbatim;
                if (Bool(o, "color") == true || Bool(o, "ansi") == true) flags |= TriggerFlags.MatchColor;
                if (Bool(o, "input") == true) t.TriggerType = TriggerConditionType.CommandInput;
                if ((flags & (TriggerFlags.OnLine | TriggerFlags.OnPrompt)) == 0 && t.TriggerType == TriggerConditionType.Pattern)
                    errors.Add("a trigger with newline false must have prompt true (else it never fires).");
                t.Flags = flags;
                if (script.Trim().Length == 0) warnings.Add("The trigger has no script.");
                item = t;
                break;
            }
            case "macro":
            {
                var key = name.ToUpperInvariant();
                if (key.Length == 0) errors.Add("a macro needs a \"name\": the key (F1, CTRL-A, ALT-F2).");
                else if (!KeyName().IsMatch(key)) errors.Add($"\"{name}\" is not a key name aMUD knows (F1..F12, CTRL-A, ALT-F2, SHIFT-F5, KEY_PAD8).");
                RequireScript(errors, script);
                item = new Macro { Key = key, Script = script, Language = language };
                break;
            }
            case "variable":
            {
                if (name.Length == 0 || name.Any(char.IsWhiteSpace)) errors.Add("a variable needs a \"name\" without spaces.");
                var v = new Variable { Name = name.TrimStart('@'), Value = p.Value ?? "" };
                switch (Text(o?["type"])?.Trim().ToLowerInvariant())
                {
                    case null or "" or "auto": break;
                    case "string": v.Type = VariableType.String; break;
                    case "integer" or "int": v.Type = VariableType.Integer; break;
                    case "float" or "number": v.Type = VariableType.Float; break;
                    case "stringlist" or "list": v.Type = VariableType.StringList; break;
                    case "record" or "database": v.Type = VariableType.Record; break;
                    case var other: errors.Add($"variable type \"{other}\" is not auto, string, integer, float, stringlist or record."); break;
                }
                item = v;
                break;
            }
            case "event":
            {
                if (name.Length == 0) errors.Add("an event handler needs a \"name\": the event (onConnect, gmcp.Char.Vitals...).");
                RequireScript(errors, script);
                var e = new EventSetting { EventName = name, Script = script, Language = language };
                e.Parameters.AddRange(p.Parameters);
                item = e;
                break;
            }
            case "function":
            {
                if (name.Length == 0 || name.Any(char.IsWhiteSpace)) errors.Add("a function needs a \"name\" without spaces.");
                RequireScript(errors, script);
                var f = new FunctionSetting { Name = name.TrimStart('@'), Script = script, Language = language };
                f.Parameters.AddRange(p.Parameters);
                item = f;
                break;
            }
            case "button":
            {
                var caption = (p.Caption ?? p.Name ?? "").Trim();
                if (caption.Length == 0) errors.Add("a button needs a \"caption\".");
                RequireScript(errors, script);
                var b = new Button { Caption = caption, Name = p.Caption is not null ? name : "", Script = script, Language = language };
                if (Bool(o, "toggle") == true)
                {
                    b.Type = ButtonType.Toggle;
                    b.OffCaption = Text(o?["off_caption"]);
                    b.OffScript = Text(o?["off_script"]);
                }
                item = b;
                break;
            }
            case "alarm":
            {
                var time = (p.Pattern ?? p.Value ?? "").Trim();
                if (!AlarmTime().IsMatch(time)) errors.Add($"an alarm needs its time as \"pattern\": *5, 30, 10:30, +10 (\"{time}\" is not one).");
                RequireScript(errors, script);
                item = new Alarm { Name = name, TimeSpec = time, Script = script, Language = language };
                break;
            }
            default:
                errors.Add($"kind \"{p.Kind}\" is not one of {string.Join(", ", Kinds)}.");
                return (null, classPath, errors, warnings);
        }

        if (Bool(o, "enabled") == false) item.Enabled = false;
        if (o?["priority"] is { } pr && Text(pr) is { } ps)
        {
            if (int.TryParse(ps, NumberStyles.Integer, CultureInfo.InvariantCulture, out var priority)) item.Priority = priority;
            else errors.Add("\"priority\" must be a whole number.");
        }
        if (p.Explanation.Trim().Length > 0) item.Comment = p.Explanation.Trim();

        // The real checks: the zScript parser (or Lua compiler) and the pattern compiler, as Check Syntax runs them.
        foreach (var problem in ScriptCheck.CheckSetting(item, context.ZMudCompatible))
        {
            var where = problem.Field + (problem.Line > 1 || problem.Column > 1 ? $" line {problem.Line} col {problem.Column}" : "");
            if (problem.Kind == ScriptProblemKind.Error) errors.Add($"{where}: {problem.Message}");
            else warnings.Add($"{where}: {problem.Message}");
        }
        if (Duplicate(item, context) is { } duplicate) warnings.Add(duplicate);
        return (item, classPath, errors, warnings);
    }

    private static T Fail<T>(List<string> errors, string message, T value)
    {
        errors.Add(message);
        return value;
    }

    private static void RequireScript(List<string> errors, string script)
    {
        if (script.Trim().Length == 0) errors.Add("\"script\" is empty.");
    }

    private static string NormaliseClass(string path, List<string> errors)
    {
        var parts = path.Replace('\\', '/').Split('/', StringSplitOptions.TrimEntries);
        var kept = parts.Where(p => p.Length > 0).ToList();
        if (kept.Any(p => p.Any(char.IsControl))) errors.Add($"class \"{path}\" is not a class path.");
        return string.Join('/', kept);
    }

    /// <summary>A setting of the same kind with the same name (or pattern, key, caption) already exists.</summary>
    private static string? Duplicate(SettingItem item, ClaudeContextSnapshot context)
    {
        var info = ClaudeContextSnapshot.Describe(item, "");
        if (info.Name.Length == 0) return null;
        var same = context.Settings.FirstOrDefault(s => s.Kind == info.Kind && string.Equals(s.Name, info.Name, StringComparison.OrdinalIgnoreCase));
        return same is null ? null
            : $"There is already a {same.Kind} \"{same.Name}\"" + (same.ClassPath.Length > 0 ? $" in {same.ClassPath}" : "") + ".";
    }

    [GeneratedRegex(@"^((CTRL|ALT|SHIFT|META)-)*(F([1-9]|1[0-9]|2[0-4])|[A-Z0-9]|KEY_?PAD.+|KEY[0-9]|ADD|SUB|MUL|DIV|DEC|ENTER|TAB|SPACE|BKSP|ESC|INS|DEL|HOME|END|PGUP|PGDN|UP|DOWN|LEFT|RIGHT|PAUSE|[-=\[\];',./`\\])$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyName();

    [GeneratedRegex(@"^[+-]?((\*?\d+(\.\d+)?|\*)(:(\*?\d+(\.\d+)?|\*)){0,2}|@\w+)$", RegexOptions.CultureInvariant)]
    private static partial Regex AlarmTime();
}
