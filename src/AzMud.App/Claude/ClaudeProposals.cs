using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AzMud.App.ViewModels;
using AzMud.Core.Model;

namespace AzMud.App.Claude;

/// <summary>What a proposal does: a new setting, a change to an existing one, or deleting one.</summary>
public enum ProposalAction
{
    Add,
    Update,
    Delete,
}

/// <summary>One setting as Claude proposed it (an item of <c>propose_settings</c>'s <c>settings</c>).</summary>
public sealed record ClaudeProposal
{
    public ProposalAction Action { get; init; }

    /// <summary>The existing setting an update or delete is about (the id <c>list_settings</c> shows).</summary>
    public string? Id { get; init; }

    public string Kind { get; init; } = "";
    public string? Name { get; init; }
    public string? Pattern { get; init; }
    public string? Script { get; init; }
    public string? Language { get; init; }
    public string? Class { get; init; }
    public string? Value { get; init; }
    public string? Caption { get; init; }

    /// <summary>The named parameters, or null when the proposal does not give them (an update keeps the setting's).</summary>
    public IReadOnlyList<string>? Parameters { get; init; }

    public JsonObject? Options { get; init; }
    public string Explanation { get; init; } = "";
}

/// <summary>
/// A proposal turned into a setting: the setting (a copy, not in any profile), the class it goes in, and what to know.
/// For an update, <see cref="Before"/> is the setting as it is (with <see cref="BeforeClassPath"/>) and <see cref="Item"/>
/// as it would be; for a delete, <see cref="Item"/> is the setting that would go.
/// </summary>
/// <param name="ClassPath">The class path ("" = the top level).</param>
public sealed record ProposedSetting(ClaudeProposal Source, SettingItem Item, string ClassPath, IReadOnlyList<string> Warnings)
{
    public ProposalAction Action => Source.Action;

    /// <summary>The id of the setting an update or delete is about (the editor's node of it).</summary>
    public string? TargetId { get; init; }

    public SettingItem? Before { get; init; }

    public string? BeforeClassPath { get; init; }
}

/// <summary>What <see cref="ClaudeProposals.Validate"/> made of a <c>propose_settings</c> call.</summary>
public sealed record ProposalResult(IReadOnlyList<ProposedSetting> Settings, IReadOnlyList<string> Errors, string? Summary)
{
    public bool IsValid => Errors.Count == 0 && Settings.Count > 0;
}

/// <summary>
/// Turns Claude's proposals into azMUD settings, checked as the package editor's Check Syntax checks them: every script with
/// the real zScript parser (or the Lua compiler) and every pattern with the real pattern compiler. A proposal adds a
/// setting, changes an existing one (found by the id <c>list_settings</c> gives; the fields given replace the setting's,
/// the others stay) or deletes one. A proposal that is not a valid setting (a missing name or pattern, an unknown kind or
/// id, a script or pattern with an error, a change that changes nothing) is an error: the tool sends the errors back to
/// Claude to fix. A duplicate of an existing setting or a zMUD-only construct is a warning, shown to the user with it.
/// </summary>
public static partial class ClaudeProposals
{
    /// <summary>The kinds Claude may propose, as <c>propose_settings</c> names them.</summary>
    public static readonly string[] Kinds = ["alias", "trigger", "macro", "variable", "event", "function", "button", "alarm"];

    /// <summary>The most settings one proposal may hold.</summary>
    public const int MaxSettings = 50;

    private static SettingKind? KindOf(string kind) => kind switch
    {
        "alias" => SettingKind.Alias,
        "trigger" => SettingKind.Trigger,
        "macro" => SettingKind.Macro,
        "variable" => SettingKind.Variable,
        "event" => SettingKind.Event,
        "function" => SettingKind.Function,
        "button" => SettingKind.Button,
        "alarm" => SettingKind.Alarm,
        _ => null,
    };

    /// <summary>The name <c>propose_settings</c> uses for a kind.</summary>
    public static string KindName(SettingKind kind) => ClaudeContextSnapshot.KindName(kind);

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
        var targets = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < array.Count; i++)
        {
            if (array[i] is not JsonObject obj)
            {
                errors.Add($"settings[{i}]: must be an object.");
                continue;
            }
            var proposal = Read(obj);
            var result = Convert(proposal, context);
            var label = $"settings[{i}] ({(proposal.Action == ProposalAction.Add ? "" : proposal.Action.ToString().ToLowerInvariant() + " ")}{proposal.Kind} {Quote(proposal.Name ?? proposal.Pattern ?? proposal.Caption ?? proposal.Id)})";
            var problems = result.Errors;
            if (result.Setting?.TargetId is { } id && !targets.Add(id)) problems = [.. problems, "the same setting is changed twice: put the changes in one entry."];
            errors.AddRange(problems.Select(p => $"{label}: {p}"));
            if (result.Setting is { } setting && problems.Count == 0) settings.Add(setting);
        }
        return new ProposalResult(errors.Count == 0 ? settings : [], errors, summary);
    }

    private static string Quote(string? s) => s is null ? "" : "\"" + (s.Length > 40 ? s[..40] + "…" : s) + "\"";

    /// <summary>A proposal from its JSON.</summary>
    public static ClaudeProposal Read(JsonObject obj) => new()
    {
        Action = (Text(obj["action"]) ?? "").Trim().ToLowerInvariant() switch
        {
            "" or "add" or "new" or "create" => ProposalAction.Add,
            "update" or "edit" or "change" or "modify" => ProposalAction.Update,
            "delete" or "remove" => ProposalAction.Delete,
            _ => (ProposalAction)(-1),
        },
        Id = Text(obj["id"])?.Trim(),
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
            _ => null,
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

    /// <summary>What <see cref="Convert"/> made of a proposal: the setting (null when it is unusable) and the errors.</summary>
    public sealed record Conversion(ProposedSetting? Setting, List<string> Errors)
    {
        public SettingItem? Item => Setting?.Item;
        public string ClassPath => Setting?.ClassPath ?? "";
        public IReadOnlyList<string> Warnings => Setting?.Warnings ?? [];
    }

    /// <summary>
    /// The setting for <paramref name="p"/>: a new one (its class the proposal's, else the snapshot's selected class), or
    /// a copy of the existing one with the proposal's fields applied (its class kept unless the proposal names another),
    /// or the one to delete. Errors make it unusable.
    /// </summary>
    public static Conversion Convert(ClaudeProposal p, ClaudeContextSnapshot context)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        if (!Enum.IsDefined(p.Action)) return new(null, ["\"action\" must be add, update or delete."]);
        if (string.IsNullOrWhiteSpace(p.Explanation))
            errors.Add(p.Action == ProposalAction.Add ? "\"explanation\" is required: say in a sentence what it does."
                : "\"explanation\" is required: say in a sentence what the change does and why.");

        ClaudeSettingInfo? target = null;
        if (p.Action != ProposalAction.Add)
        {
            if (string.IsNullOrEmpty(p.Id)) return new(null, [.. errors, $"{p.Action.ToString().ToLowerInvariant()} needs the setting's \"id\" (list_settings and get_setting show it)."]);
            target = context.FindById(p.Id);
            if (target?.Item is null) return new(null, [.. errors, $"there is no setting with id \"{p.Id}\" (list_settings shows the ids)."]);
            if (p.Kind.Length > 0 && p.Kind != target.Kind) errors.Add($"setting {p.Id} is a {target.Kind}, not a {p.Kind}.");
            if (p.Action == ProposalAction.Delete)
                return new(errors.Count > 0 ? null : new ProposedSetting(p, target.Item.Clone(newIds: false), target.ClassPath, [])
                {
                    TargetId = target.Id, Before = target.Item, BeforeClassPath = target.ClassPath,
                }, errors);
            if (KindOf(target.Kind) is null) return new(null, [.. errors, $"azMUD cannot change a {target.Kind} through Claude (only {string.Join(", ", Kinds)})."]);
        }

        SettingItem item;
        if (target?.Item is { } existing) item = existing.Clone(newIds: false);
        else if (KindOf(p.Kind) is { } kind)
        {
            item = SettingFactory.Empty(kind);
            // A new setting is in the user's chosen language unless the proposal names one; a changed one keeps its own.
            if (item is ScriptedSetting fresh) fresh.Language = context.DefaultLanguage;
        }
        else return new(null, [.. errors, $"kind \"{p.Kind}\" is not one of {string.Join(", ", Kinds)}."]);

        var classPath = NormaliseClass(p.Class ?? target?.ClassPath ?? context.TargetClass, errors);
        Apply(item, p, errors, target is null);
        Require(item, errors, warnings);
        if (target is null && p.Explanation.Trim().Length > 0) item.Comment = p.Explanation.Trim();

        // The real checks: the zScript parser (or Lua compiler) and the pattern compiler, as Check Syntax runs them.
        foreach (var problem in ScriptCheck.CheckSetting(item, context.ZMudCompatible))
        {
            var where = problem.Field + (problem.Line > 1 || problem.Column > 1 ? $" line {problem.Line} col {problem.Column}" : "");
            if (problem.Kind == ScriptProblemKind.Error) errors.Add($"{where}: {problem.Message}");
            else warnings.Add($"{where}: {problem.Message}");
        }
        if (Duplicate(item, target?.Id, context) is { } duplicate) warnings.Add(duplicate);
        if (target is not null && classPath == target.ClassPath
            && SettingSnapshot.Fingerprint(item) == SettingSnapshot.Fingerprint(target.Item!))
            errors.Add("the update changes nothing: give the fields that change.");
        if (errors.Count > 0) return new(null, errors);
        return new(new ProposedSetting(p, item, classPath, warnings) { TargetId = target?.Id, Before = target?.Item, BeforeClassPath = target?.ClassPath }, errors);
    }

    /// <summary>The proposal's fields onto <paramref name="item"/> (only those it gives: an update keeps the rest).</summary>
    private static void Apply(SettingItem item, ClaudeProposal p, List<string> errors, bool isNew)
    {
        var o = p.Options;
        var name = p.Name?.Trim();
        if (item is ScriptedSetting s)
        {
            if (p.Script is { } script) s.Script = script.Replace("\r\n", "\n", StringComparison.Ordinal);
            switch (p.Language?.Trim().ToLowerInvariant())
            {
                case null or "": break;
                case "zscript" or "cscript" or "zmud" or "cmud": s.Language = ScriptLanguage.ZScript; break;
                case "lua": s.Language = ScriptLanguage.Lua; break;
                case var other: errors.Add($"language \"{other}\" is not one azMUD runs (zscript or lua)."); break;
            }
        }
        switch (item)
        {
            case Alias a:
                if (name is not null) a.Name = name;
                if (Bool(o, "regex") is { } regex) a.IsRegex = regex;
                if (p.Parameters is { } ap)
                {
                    a.Parameters.Clear();
                    a.Parameters.AddRange(ap);
                }
                break;
            case Trigger t:
                if (name is not null) t.Name = name;
                if (p.Pattern is { } pattern) t.Pattern = pattern;
                if (Bool(o, "regex") is { } re) t.PatternType = re ? TriggerPatternType.Regex : TriggerPatternType.ZMud;
                void Flag(string key, TriggerFlags flag)
                {
                    if (Bool(o, key) is { } on) t.Flags = on ? t.Flags | flag : t.Flags & ~flag;
                }
                Flag("newline", TriggerFlags.OnLine);
                Flag("prompt", TriggerFlags.OnPrompt);
                Flag("case_sensitive", TriggerFlags.CaseSensitive);
                Flag("case", TriggerFlags.CaseSensitive);
                Flag("repeat", TriggerFlags.RepeatMatches);
                Flag("stop", TriggerFlags.StopFurther);
                Flag("verbatim", TriggerFlags.Verbatim);
                Flag("color", TriggerFlags.MatchColor);
                Flag("ansi", TriggerFlags.MatchColor);
                if (Bool(o, "input") is { } input)
                    t.TriggerType = input ? TriggerConditionType.CommandInput
                        : t.TriggerType == TriggerConditionType.CommandInput ? TriggerConditionType.Pattern : t.TriggerType;
                break;
            case Macro m:
                if (name is not null) m.Key = name.ToUpperInvariant();
                break;
            case Variable v:
                if (name is not null) v.Name = name.TrimStart('@');
                if (p.Value is { } value) v.Value = value;
                switch (Text(o?["type"])?.Trim().ToLowerInvariant())
                {
                    case null or "": break;
                    case "auto": v.Type = VariableType.Auto; break;
                    case "string": v.Type = VariableType.String; break;
                    case "integer" or "int": v.Type = VariableType.Integer; break;
                    case "float" or "number": v.Type = VariableType.Float; break;
                    case "stringlist" or "list": v.Type = VariableType.StringList; break;
                    case "record" or "database": v.Type = VariableType.Record; break;
                    case var other: errors.Add($"variable type \"{other}\" is not auto, string, integer, float, stringlist or record."); break;
                }
                break;
            case EventSetting e:
                if (name is not null) e.EventName = name;
                if (p.Parameters is { } ep)
                {
                    e.Parameters.Clear();
                    e.Parameters.AddRange(ep);
                }
                break;
            case FunctionSetting f:
                if (name is not null) f.Name = name.TrimStart('@');
                if (p.Parameters is { } fp)
                {
                    f.Parameters.Clear();
                    f.Parameters.AddRange(fp);
                }
                break;
            case Button b:
                if (p.Caption is { } caption)
                {
                    b.Caption = caption.Trim();
                    if (name is not null) b.Name = name;
                }
                else if (name is not null)
                {
                    if (isNew) b.Caption = name;
                    else b.Name = name;
                }
                if (Bool(o, "toggle") is { } toggle) b.Type = toggle ? ButtonType.Toggle : b.Type == ButtonType.Toggle ? ButtonType.Push : b.Type;
                if (Text(o?["off_caption"]) is { } offCaption) b.OffCaption = offCaption;
                if (Text(o?["off_script"]) is { } offScript) b.OffScript = offScript;
                break;
            case Alarm al:
                if (name is not null) al.Name = name;
                if ((p.Pattern ?? p.Value)?.Trim() is { } time) al.TimeSpec = time;
                break;
        }
        if (Bool(o, "enabled") is { } enabled) item.Enabled = enabled;
        if (o?["priority"] is { } pr && Text(pr) is { } ps)
        {
            if (int.TryParse(ps, NumberStyles.Integer, CultureInfo.InvariantCulture, out var priority)) item.Priority = priority;
            else errors.Add("\"priority\" must be a whole number.");
        }
    }

    /// <summary>What the setting needs to be usable (a new one, or an existing one as changed).</summary>
    private static void Require(SettingItem item, List<string> errors, List<string> warnings)
    {
        void Script(ScriptedSetting s)
        {
            if (s.Script.Trim().Length == 0) errors.Add("\"script\" is empty.");
        }
        switch (item)
        {
            case Alias a:
                if (a.Name.Length == 0) errors.Add("an alias needs a \"name\" (the command typed).");
                else if (!a.IsRegex && a.Name.Any(char.IsWhiteSpace)) errors.Add("an alias name cannot contain spaces (the arguments follow it).");
                Script(a);
                break;
            case Trigger t:
                if (t.Pattern.Trim().Length == 0) errors.Add("a trigger needs a \"pattern\".");
                if ((t.Flags & (TriggerFlags.OnLine | TriggerFlags.OnPrompt)) == 0 && t.TriggerType == TriggerConditionType.Pattern)
                    errors.Add("a trigger with newline false must have prompt true (else it never fires).");
                if (t.Script.Trim().Length == 0) warnings.Add("The trigger has no script.");
                break;
            case Macro m:
                if (m.Key.Length == 0) errors.Add("a macro needs a \"name\": the key (F1, CTRL-A, ALT-F2).");
                else if (!KeyName().IsMatch(m.Key)) errors.Add($"\"{m.Key}\" is not a key name azMUD knows (F1..F12, CTRL-A, ALT-F2, SHIFT-F5, KEY_PAD8).");
                Script(m);
                break;
            case Variable v:
                if (v.Name.Length == 0 || v.Name.Any(char.IsWhiteSpace)) errors.Add("a variable needs a \"name\" without spaces.");
                break;
            case EventSetting e:
                if (e.EventName.Trim().Length == 0) errors.Add("an event handler needs a \"name\": the event (onConnect, gmcp.Char.Vitals...).");
                Script(e);
                break;
            case FunctionSetting f:
                if (f.Name.Length == 0 || f.Name.Any(char.IsWhiteSpace)) errors.Add("a function needs a \"name\" without spaces.");
                Script(f);
                break;
            case Button b:
                if (b.Caption.Trim().Length == 0) errors.Add("a button needs a \"caption\".");
                Script(b);
                break;
            case Alarm al:
                if (!AlarmTime().IsMatch(al.TimeSpec)) errors.Add($"an alarm needs its time as \"pattern\": *5, 30, 10:30, +10 (\"{al.TimeSpec}\" is not one).");
                Script(al);
                break;
        }
    }

    private static string NormaliseClass(string path, List<string> errors)
    {
        var parts = path.Replace('\\', '/').Split('/', StringSplitOptions.TrimEntries);
        var kept = parts.Where(p => p.Length > 0).ToList();
        if (kept.Any(p => p.Any(char.IsControl))) errors.Add($"class \"{path}\" is not a class path.");
        return string.Join('/', kept);
    }

    /// <summary>Another setting of the same kind with the same name (or pattern, key, caption) exists already.</summary>
    private static string? Duplicate(SettingItem item, string? self, ClaudeContextSnapshot context)
    {
        var info = ClaudeContextSnapshot.Describe(item, "");
        if (info.Name.Length == 0) return null;
        var same = context.Settings.FirstOrDefault(s => s.Id != self && s.Kind == info.Kind && string.Equals(s.Name, info.Name, StringComparison.OrdinalIgnoreCase));
        return same is null ? null
            : $"There is already a {same.Kind} \"{same.Name}\"" + (same.ClassPath.Length > 0 ? $" in {same.ClassPath}" : "") + $" (id {same.Id}): change that one instead?";
    }

    [GeneratedRegex(@"^((CTRL|ALT|SHIFT|META)-)*(F([1-9]|1[0-9]|2[0-4])|[A-Z0-9]|KEY_?PAD.+|KEY[0-9]|ADD|SUB|MUL|DIV|DEC|ENTER|TAB|SPACE|BKSP|ESC|INS|DEL|HOME|END|PGUP|PGDN|UP|DOWN|LEFT|RIGHT|PAUSE|[-=\[\];',./`\\])$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyName();

    [GeneratedRegex(@"^[+-]?((\*?\d+(\.\d+)?|\*)(:(\*?\d+(\.\d+)?|\*)){0,2}|@\w+)$", RegexOptions.CultureInvariant)]
    private static partial Regex AlarmTime();
}
