namespace AMud.Core.Model;

public enum ScriptLanguage
{
    /// <summary>zMUD / cMUD scripting language (zScript / cScript). One interpreter handles both dialects.</summary>
    ZScript,
    Lua,
}

public enum SettingKind
{
    Class,
    Alias,
    Trigger,
    Variable,
    Alarm,
    Macro,
    Button,
    Event,
    Path,
    Gauge,
    StatusBar,
}

/// <summary>
/// Base class for every item in the settings tree. Mirrors zMUD/cMUD's model where all settings
/// live in a tree of classes (folders), each of which can be enabled or disabled.
/// </summary>
public abstract class SettingItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>Alias name, variable name, trigger ID, class name, key name, etc. May be empty for unnamed triggers.</summary>
    public string Name { get; set; } = "";

    public bool Enabled { get; set; } = true;

    /// <summary>Lower number = evaluated earlier (zMUD/cMUD priority semantics).</summary>
    public int Priority { get; set; }

    public string? Comment { get; set; }

    public ClassFolder? Parent { get; internal set; }

    public abstract SettingKind Kind { get; }

    /// <summary>Enabled and every containing class is enabled.</summary>
    public bool IsEffectivelyEnabled => Enabled && (Parent?.IsEffectivelyEnabled ?? true);

    /// <summary>Class path in cMUD notation, e.g. "Combat/Healing". Empty for the root.</summary>
    public string ClassPath => Parent is null || Parent.Parent is null && Parent.IsRoot
        ? ""
        : Parent.FullPath;
}

public abstract class ScriptedSetting : SettingItem
{
    public string Script { get; set; } = "";
    public ScriptLanguage Language { get; set; } = ScriptLanguage.ZScript;
}

public sealed class ClassFolder : SettingItem
{
    private readonly List<SettingItem> _children = new();

    public override SettingKind Kind => SettingKind.Class;

    public bool IsRoot { get; init; }

    /// <summary>cMUD "enable on connect"/"disable on connect" style flags.</summary>
    public ClassFlags Flags { get; set; }

    public IReadOnlyList<SettingItem> Children => _children;

    public string FullPath => IsRoot || Parent is null
        ? ""
        : string.IsNullOrEmpty(Parent.FullPath) ? Name : Parent.FullPath + "/" + Name;

    public T Add<T>(T item) where T : SettingItem
    {
        item.Parent?._children.Remove(item);
        item.Parent = this;
        _children.Add(item);
        return item;
    }

    public void Insert(int index, SettingItem item)
    {
        item.Parent?._children.Remove(item);
        item.Parent = this;
        _children.Insert(index, item);
    }

    public bool Remove(SettingItem item)
    {
        if (!_children.Remove(item)) return false;
        item.Parent = null;
        return true;
    }

    /// <summary>Depth-first enumeration of all descendants (not including this).</summary>
    public IEnumerable<SettingItem> Descendants()
    {
        foreach (var c in _children)
        {
            yield return c;
            if (c is ClassFolder f)
                foreach (var d in f.Descendants()) yield return d;
        }
    }

    /// <summary>Finds a direct child class by name (case-insensitive).</summary>
    public ClassFolder? FindClass(string name) =>
        _children.OfType<ClassFolder>().FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Resolves a path like "Combat/Healing" (also accepts '\\' and '|' separators), optionally creating missing classes.</summary>
    public ClassFolder? ResolveClass(string path, bool create = false)
    {
        var node = this;
        foreach (var part in path.Split('/', '\\', '|').Where(p => p.Length > 0))
        {
            var next = node.FindClass(part);
            if (next is null)
            {
                if (!create) return null;
                next = node.Add(new ClassFolder { Name = part });
            }
            node = next;
        }
        return node;
    }
}

[Flags]
public enum ClassFlags
{
    None = 0,
    EnableOnConnect = 1,
    DisableOnConnect = 2,
    /// <summary>cMUD "global" module / package root.</summary>
    Module = 4,
}

public sealed class Alias : ScriptedSetting
{
    public override SettingKind Kind => SettingKind.Alias;

    /// <summary>cMUD allows aliases whose name is a pattern (e.g. regex aliases).</summary>
    public bool IsRegex { get; set; }
}

public enum TriggerPatternType
{
    /// <summary>zMUD/cMUD pattern syntax (*, %d, %w, {a|b}, ^, $, ...).</summary>
    ZMud,
    Regex,
}

[Flags]
public enum TriggerFlags
{
    None = 0,
    /// <summary>Fire on each received line (default in zMUD).</summary>
    OnLine = 1,
    /// <summary>Fire on prompts / partial lines not terminated by newline.</summary>
    OnPrompt = 2,
    /// <summary>Fire when the user sends a matching command.</summary>
    OnInput = 4,
    CaseSensitive = 8,
    /// <summary>Match against the ANSI-coded line rather than plain text.</summary>
    MatchColor = 16,
    /// <summary>Fire for every match within the line, not just the first.</summary>
    RepeatMatches = 32,
    /// <summary>Stop trigger processing for this line after this trigger fires.</summary>
    StopFurther = 64,
    /// <summary>Delete after firing once (#TEMP).</summary>
    Temporary = 128,
    /// <summary>cMUD "trigger on newline" (OnLine) + "trigger on prompt" both set.</summary>
    Default = OnLine,
}

public enum TriggerConditionType
{
    /// <summary>Next line(s) matching pattern.</summary>
    Pattern,
    /// <summary>Pattern must match within N lines (Param).</summary>
    WithinLines,
    /// <summary>Pattern must match on exactly the next line.</summary>
    NextLine,
    /// <summary>Fires after Param milliseconds.</summary>
    Wait,
    /// <summary>Pattern must match within Param milliseconds.</summary>
    Duration,
    /// <summary>Skip Param lines, then fire.</summary>
    Skip,
    /// <summary>Re-parse the current line against the next state.</summary>
    Reparse,
    /// <summary>Loop back to a previous state while pattern matches.</summary>
    LoopPattern,
    /// <summary>Evaluate expression rather than a pattern.</summary>
    Expression,
    /// <summary>Always true; used with #COND manual state advance.</summary>
    Manual,
    /// <summary>Fire on the next Param lines regardless of content.</summary>
    LoopLines,
    /// <summary>Keep firing while an expression is true.</summary>
    LoopExpression,
    /// <summary>Timed state (#ALARM-style time pattern in Pattern).</summary>
    Alarm,
    /// <summary>Matches commands the user sends (#ONINPUT).</summary>
    CommandInput,
    /// <summary>Fires on an MXP tag (#MXPTRIG).</summary>
    Mxp,
    /// <summary>Fires on a telnet option negotiation / subnegotiation.</summary>
    Telnet,
    /// <summary>Fires on a GMCP message.</summary>
    Gmcp,
}

/// <summary>Additional state in a multi-state trigger (cMUD #CONDITION). State 0 is the trigger itself.</summary>
public sealed class TriggerCondition
{
    public string Pattern { get; set; } = "";
    public TriggerPatternType PatternType { get; set; } = TriggerPatternType.ZMud;
    public TriggerConditionType ConditionType { get; set; } = TriggerConditionType.Pattern;

    /// <summary>Line count / millisecond parameter depending on <see cref="ConditionType"/>.</summary>
    public int Param { get; set; }

    public string Script { get; set; } = "";
    public ScriptLanguage Language { get; set; } = ScriptLanguage.ZScript;
    public TriggerFlags Flags { get; set; } = TriggerFlags.Default;
}

public sealed class Trigger : ScriptedSetting
{
    public override SettingKind Kind => SettingKind.Trigger;

    public string Pattern { get; set; } = "";
    public TriggerPatternType PatternType { get; set; } = TriggerPatternType.ZMud;
    public TriggerFlags Flags { get; set; } = TriggerFlags.Default;

    /// <summary>Type of state 0 (pattern, expression, alarm, input, MXP...). Pattern for ordinary triggers.</summary>
    public TriggerConditionType TriggerType { get; set; } = TriggerConditionType.Pattern;

    /// <summary>Extra states (cMUD multi-state triggers). Empty for a plain trigger.</summary>
    public List<TriggerCondition> Conditions { get; } = new();

    public bool Has(TriggerFlags f) => (Flags & f) == f;
}

public enum VariableType
{
    /// <summary>cMUD auto-type: string that behaves as number/list depending on use.</summary>
    Auto,
    String,
    Integer,
    Float,
    /// <summary>"a|b|c" string list.</summary>
    StringList,
    /// <summary>cMUD database variable (key/value table), stored as "key=value|key2=value2" or JSON.</summary>
    Record,
    /// <summary>Value is an expression evaluated on each read (#FUNCTION style / zMUD expanded vars).</summary>
    Expression,
    /// <summary>Holds JSON (e.g. imported GMCP data).</summary>
    Json,
}

public sealed class Variable : SettingItem
{
    public override SettingKind Kind => SettingKind.Variable;

    /// <summary>Raw textual value in zMUD/cMUD representation (string lists use '|', records use cMUD db syntax).</summary>
    public string Value { get; set; } = "";

    public VariableType Type { get; set; } = VariableType.Auto;

    public string? DefaultValue { get; set; }

    /// <summary>If true, the variable is reset to <see cref="DefaultValue"/> on load and not persisted.</summary>
    public bool UseDefault { get; set; }
}

/// <summary>Timed trigger (#ALARM / zMUD tick timers).</summary>
public sealed class Alarm : ScriptedSetting
{
    public override SettingKind Kind => SettingKind.Alarm;

    /// <summary>
    /// cMUD time pattern "h:m:s" (missing hours/minutes default to *). Each field is a number, "*" or "*N"
    /// (divisible by N): "*5" = every 5 seconds, "30" = at :30 past every minute, "10:30" = minute 10 second 30
    /// of every hour, "3:00:00" = daily at 3am, "+N" = once after N seconds, "-N" = connection-time relative.
    /// </summary>
    public string TimeSpec { get; set; } = "";

    public bool Temporary { get; set; }
}

public sealed class Macro : ScriptedSetting
{
    public override SettingKind Kind => SettingKind.Macro;

    /// <summary>Key chord in zMUD notation, e.g. "F1", "CTRL-A", "ALT-F2", "KEY_PAD8", "SHIFT-F5".</summary>
    public string Key { get => Name; set => Name = value; }
}

public sealed class Button : ScriptedSetting
{
    public override SettingKind Kind => SettingKind.Button;

    public string Caption { get; set; } = "";

    /// <summary>For toggle buttons: caption and script used when "off".</summary>
    public string? OffCaption { get; set; }
    public string? OffScript { get; set; }
    public bool IsToggle { get; set; }
}

/// <summary>Named event handler (#EVENT / cMUD event system, e.g. onConnect, onRoomEnter, GMCP events).</summary>
public sealed class EventHandler : ScriptedSetting
{
    public override SettingKind Kind => SettingKind.Event;

    public string EventName { get => Name; set => Name = value; }

    /// <summary>Parameter names (cMUD "$param1,$param2").</summary>
    public List<string> Parameters { get; } = new();
}

/// <summary>zMUD #PATH: a named speedwalk.</summary>
public sealed class PathSetting : SettingItem
{
    public override SettingKind Kind => SettingKind.Path;

    public string Speedwalk { get; set; } = "";
}

/// <summary>Status bar / gauge definitions (#STATUS, #GAUGE). Kept generic so importers can round-trip them.</summary>
public sealed class Gauge : SettingItem
{
    public override SettingKind Kind => SettingKind.Gauge;

    public string Caption { get; set; } = "";
    public string ValueExpression { get; set; } = "";
    public string MaxExpression { get; set; } = "";
    public string? Color { get; set; }
}

public sealed class StatusBarItem : SettingItem
{
    public override SettingKind Kind => SettingKind.StatusBar;

    public string Expression { get; set; } = "";
}
