using AzMud.Core.Mapping;
using AzMud.Core.Text;

namespace AzMud.Core.Model;

public enum ScriptLanguage
{
    /// <summary>zMUD / cMUD scripting language (zScript / cScript). One interpreter handles both dialects.</summary>
    ZScript,
    Lua,
}

/// <summary>The kind of a setting. New kinds are appended so stored numeric values keep their meaning.</summary>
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
    /// <summary>User function (#FUNCTION): <see cref="FunctionSetting"/>.</summary>
    Function,
    /// <summary>Speed-menu item (#MENU): <see cref="MenuItem"/>.</summary>
    Menu,
    /// <summary>Tab-completion word (#TAB): <see cref="TabWord"/>.</summary>
    TabWord,
    /// <summary>Speedwalk / mapper direction (#DIR): <see cref="DirectionSetting"/>.</summary>
    Direction,
    /// <summary>Map location marker (#LOCATION, cMUD package kind 14): <see cref="LocationSetting"/>.</summary>
    Location,
}

/// <summary>
/// Base class for every item in the settings tree. Mirrors zMUD/cMUD's model where all settings
/// live in a tree of classes (folders), each of which can be enabled or disabled.
/// </summary>
public abstract class SettingItem
{
    public string Id { get; set; } = NewId();

    /// <summary>Alias name, variable name, trigger ID, class name, key name, etc. May be empty for unnamed triggers.</summary>
    public string Name { get; set; } = "";

    public bool Enabled { get; set; } = true;

    /// <summary>Lower number = evaluated earlier (zMUD/cMUD priority semantics).</summary>
    public int Priority { get; set; }

    public string? Comment { get; set; }

    /// <summary>
    /// Not saved (cMUD "Not saved" option, <c>#TEMPVAR</c>, settings created at runtime with Lua function callbacks).
    /// The setting works normally for the session, but persistence (native profiles and package export) skips it,
    /// together with everything inside it when it is a class.
    /// </summary>
    public bool Transient { get; set; }

    /// <summary>
    /// Extra per-setting properties that have no first-class member, e.g. button geometry and colours, gauge colours,
    /// cMUD attributes azMUD does not interpret. Keys are case-insensitive; by convention they are namespaced
    /// (<c>button.width</c>, <c>gauge.lowColor</c>, <c>cmud.json</c>, <c>xml:@attr</c>). They survive native
    /// persistence, <see cref="Clone"/> and cMUD export where a known encoding exists.
    /// </summary>
    public Dictionary<string, string> Extensions { get; private set; } = NewExtensions();

    public ClassFolder? Parent { get; internal set; }

    public abstract SettingKind Kind { get; }

    /// <summary>
    /// Active when this item's own switch is on. Classes do not affect their contents: toggling a folder writes
    /// every item in its subtree (see <see cref="ClassFolder.SetEnabledTree"/>), so there is no parent lookup here.
    /// </summary>
    public bool IsEffectivelyEnabled => Enabled;

    /// <summary>This setting or a containing class is <see cref="Transient"/> (so it is not saved).</summary>
    public bool IsEffectivelyTransient => Transient || (Parent?.IsEffectivelyTransient ?? false);

    /// <summary>Class path in cMUD notation, e.g. "Combat/Healing". Empty for the root.</summary>
    public string ClassPath => Parent is null || Parent.Parent is null && Parent.IsRoot
        ? ""
        : Parent.FullPath;

    /// <summary>Gets an extension value, or null.</summary>
    public string? GetExtension(string key) => Extensions.TryGetValue(key, out var v) ? v : null;

    /// <summary>Sets an extension value; null removes it.</summary>
    public void SetExtension(string key, string? value)
    {
        if (value is null) Extensions.Remove(key);
        else Extensions[key] = value;
    }

    /// <summary>
    /// Creates a deep copy (lists, trigger states, extensions and, for classes, the whole subtree). The copy has no
    /// parent. With <paramref name="newIds"/> the copy and its descendants get fresh <see cref="Id"/>s (copy/paste);
    /// otherwise ids are kept (snapshots).
    /// </summary>
    public SettingItem Clone(bool newIds = true)
    {
        var copy = (SettingItem)MemberwiseClone();
        copy.Parent = null;
        if (newIds) copy.Id = NewId();
        copy.Extensions = new Dictionary<string, string>(Extensions, StringComparer.OrdinalIgnoreCase);
        CloneMembers(copy, newIds);
        return copy;
    }

    /// <summary>Copies the mutable members of a derived class into <paramref name="copy"/> (a memberwise clone).</summary>
    protected virtual void CloneMembers(SettingItem copy, bool newIds) { }

    /// <summary>
    /// Copies every property of <paramref name="source"/> (same type) into this setting, keeping this setting's
    /// <see cref="Id"/>, <see cref="Parent"/> and, for classes, children. The settings editor uses it to apply a draft
    /// to the live setting without replacing the object the engines hold.
    /// </summary>
    /// <exception cref="ArgumentException">The source is a different type.</exception>
    public void CopyFrom(SettingItem source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.GetType() != GetType())
            throw new ArgumentException($"Cannot copy a {source.GetType().Name} into a {GetType().Name}.", nameof(source));
        if (ReferenceEquals(source, this)) return;
        Name = source.Name;
        Enabled = source.Enabled;
        Priority = source.Priority;
        Comment = source.Comment;
        Transient = source.Transient;
        Extensions = new Dictionary<string, string>(source.Extensions, StringComparer.OrdinalIgnoreCase);
        CopyMembers(source);
    }

    /// <summary>Copies the members of a derived class from <paramref name="source"/> (see <see cref="CopyFrom"/>).</summary>
    protected virtual void CopyMembers(SettingItem source) { }

    private static string NewId() => Guid.NewGuid().ToString("N");

    private static Dictionary<string, string> NewExtensions() => new(StringComparer.OrdinalIgnoreCase);
}

public abstract class ScriptedSetting : SettingItem
{
    public string Script { get; set; } = "";
    public ScriptLanguage Language { get; set; } = ScriptLanguage.ZScript;

    protected override void CopyMembers(SettingItem source)
    {
        var s = (ScriptedSetting)source;
        Script = s.Script;
        Language = s.Language;
        CopyScriptedMembers(s);
    }

    /// <summary>Copies the members of a derived scripted setting (see <see cref="SettingItem.CopyFrom"/>).</summary>
    protected virtual void CopyScriptedMembers(ScriptedSetting source) { }
}

/// <summary>What a class folder represents. cMUD packages have windows, modules and map objects at the top level.</summary>
public enum ClassObjectType
{
    /// <summary>An ordinary class folder.</summary>
    Class,
    /// <summary>A cMUD window (the session window or a child/docked window): package kind 0.</summary>
    Window,
    /// <summary>A cMUD module (a library container shared across windows): package kind 0.</summary>
    Module,
    /// <summary>A cMUD map object (package kind 0 with a map database): holds map-related settings.</summary>
    Map,
}

public sealed class ClassFolder : SettingItem
{
    private List<SettingItem> _children = new();

    public override SettingKind Kind => SettingKind.Class;

    public bool IsRoot { get; init; }

    /// <summary>cMUD class options (#CLASS name {enable|disable|remove|hidden|menu|setdef}).</summary>
    public ClassFlags Flags { get; set; }

    /// <summary>Folder, window, module or map object. Windows, modules and maps normally sit at the top level.</summary>
    public ClassObjectType ObjectType { get; set; } = ClassObjectType.Class;

    /// <summary>True for windows, modules and map objects (cMUD package-root containers).</summary>
    public bool IsObject => ObjectType != ClassObjectType.Class;

    /// <summary>cMUD object GUID (<c>{...}</c>) of a window, module or map object; referenced by layouts and locations.</summary>
    public string? Guid { get; set; }

    /// <summary>Script run when the class becomes enabled (cMUD 3.01 class OnEnable script). Empty = none.</summary>
    public string OnEnableScript { get; set; } = "";

    /// <summary>Script run when the class becomes disabled (cMUD 3.01 class OnDisable script). Empty = none.</summary>
    public string OnDisableScript { get; set; } = "";

    /// <summary>Language of <see cref="OnEnableScript"/> and <see cref="OnDisableScript"/>.</summary>
    public ScriptLanguage ScriptLanguage { get; set; } = ScriptLanguage.ZScript;

    public bool Has(ClassFlags f) => (Flags & f) == f;

    /// <summary>
    /// Sets this folder, every nested folder and every setting inside them to <paramref name="enabled"/>
    /// (#CLASS name 0/1 semantics). The settings' own switches are written, not just their effective state.
    /// </summary>
    public void SetEnabledTree(bool enabled)
    {
        Enabled = enabled;
        foreach (var item in Descendants())
            item.Enabled = enabled;
    }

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

    protected override void CopyMembers(SettingItem source)
    {
        var f = (ClassFolder)source;
        Flags = f.Flags;
        ObjectType = f.ObjectType;
        Guid = f.Guid;
        OnEnableScript = f.OnEnableScript;
        OnDisableScript = f.OnDisableScript;
        ScriptLanguage = f.ScriptLanguage;
    }

    protected override void CloneMembers(SettingItem copy, bool newIds)
    {
        var folder = (ClassFolder)copy;
        folder._children = new List<SettingItem>(_children.Count);
        foreach (var child in _children)
        {
            var c = child.Clone(newIds);
            c.Parent = folder;
            folder._children.Add(c);
        }
    }
}

/// <summary>cMUD class options, in the order of the <c>#CLASS name {options}</c> keyword list.</summary>
[Flags]
public enum ClassFlags
{
    None = 0,
    /// <summary><c>enable</c>: enable the class when connecting.</summary>
    EnableOnConnect = 1,
    /// <summary><c>disable</c>: disable the class when connecting.</summary>
    DisableOnConnect = 2,
    /// <summary><c>remove</c>: do not load inherited settings in this class.</summary>
    Remove = 4,
    /// <summary><c>hidden</c>: not shown in the settings editor tree.</summary>
    Hidden = 8,
    /// <summary><c>menu</c>: a sub-menu class; its <see cref="MenuItem"/>s form a submenu of a speed menu item.</summary>
    SubMenu = 16,
    /// <summary><c>setdef</c>: the class becomes the default class while its settings execute.</summary>
    SetDefault = 32,
}

public sealed class Alias : ScriptedSetting
{
    public override SettingKind Kind => SettingKind.Alias;

    /// <summary>cMUD allows aliases whose name is a pattern (e.g. regex aliases).</summary>
    public bool IsRegex { get; set; }

    /// <summary>
    /// Named parameters (<c>#ALIAS kk($target,$n)</c>, package <c>&lt;arglist&gt;</c>), as declared: usually with a leading
    /// <c>$</c>, which cMUD also allows to be omitted. They become locals bound to <c>%1..</c>.
    /// </summary>
    public List<string> Parameters { get; private set; } = new();

    /// <summary>zMUD-compatible "Auto append": unused arguments are appended to the expanded alias.</summary>
    public bool AutoAppend { get; set; }

    /// <summary>cMUD "parse arguments" (Lua <c>parsearg</c>). When false the arguments are passed as one unparsed string.</summary>
    public bool ParseArguments { get; set; } = true;

    protected override void CopyScriptedMembers(ScriptedSetting source)
    {
        var a = (Alias)source;
        IsRegex = a.IsRegex;
        Parameters = new List<string>(a.Parameters);
        AutoAppend = a.AutoAppend;
        ParseArguments = a.ParseArguments;
    }

    protected override void CloneMembers(SettingItem copy, bool newIds) => ((Alias)copy).Parameters = new List<string>(Parameters);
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
    /// <summary>Stop trigger processing for this line after this trigger fires (Lua <c>exclusive</c>).</summary>
    StopFurther = 64,
    /// <summary>Delete after firing once (#TEMP).</summary>
    Temporary = 128,
    /// <summary>cMUD <c>verbatim</c>: the pattern is matched literally (no wildcards).</summary>
    Verbatim = 256,
    /// <summary>
    /// cMUD <c>notrig</c> (the editor's "Trigger on Trigger" unticked): other triggers do not fire on text this trigger's
    /// script generates while it runs (e.g. <c>#SHOW</c>).
    /// </summary>
    NoTriggerOnTrigger = 512,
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
    /// <summary>Fire on the next Param matches.</summary>
    LoopPattern,
    /// <summary>Evaluate expression rather than a pattern.</summary>
    Expression,
    /// <summary>Always true; used with #COND manual state advance.</summary>
    Manual,
    /// <summary>Fire on any match within the next Param lines, then advance (an empty pattern matches every line).</summary>
    LoopLines,
    /// <summary>Fire once per line while an expression is true, up to Param times; advance when it is false.</summary>
    LoopExpression,
    /// <summary>Timed state (#ALARM-style time pattern in Pattern).</summary>
    Alarm,
    /// <summary>Matches commands the user sends (#ONINPUT).</summary>
    CommandInput,
    /// <summary>Fires on an MXP tag (#MXPTRIG).</summary>
    Mxp,
    /// <summary>Fires on a telnet option negotiation / subnegotiation (Param = option number).</summary>
    Telnet,
    /// <summary>Fires on a GMCP message (the pattern matches the package name).</summary>
    Gmcp,
}

/// <summary>Additional state in a multi-state trigger (cMUD #CONDITION). State 0 is the trigger itself.</summary>
public sealed class TriggerCondition
{
    /// <summary>The state's own ID (cMUD's trigger ID on a <c>#COND</c> state; empty = none).</summary>
    public string Name { get; set; } = "";

    public string Pattern { get; set; } = "";
    public TriggerPatternType PatternType { get; set; } = TriggerPatternType.ZMud;
    public TriggerConditionType ConditionType { get; set; } = TriggerConditionType.Pattern;

    /// <summary>Line count / millisecond parameter depending on <see cref="ConditionType"/>.</summary>
    public int Param { get; set; }

    public string Script { get; set; } = "";
    public ScriptLanguage Language { get; set; } = ScriptLanguage.ZScript;
    public TriggerFlags Flags { get; set; } = TriggerFlags.Default;

    /// <summary>cMUD "Line Color" (<c>line=color</c>): the line must start in this colour (name, number or <c>#rrggbb</c>).</summary>
    public string? LineColor { get; set; }

    /// <summary>Per-state extension properties (see <see cref="SettingItem.Extensions"/>).</summary>
    public Dictionary<string, string> Extensions { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    public TriggerCondition Clone()
    {
        var c = (TriggerCondition)MemberwiseClone();
        c.Extensions = new Dictionary<string, string>(Extensions, StringComparer.OrdinalIgnoreCase);
        return c;
    }
}

public sealed class Trigger : ScriptedSetting
{
    public override SettingKind Kind => SettingKind.Trigger;

    /// <summary>The name prefix of the temporary trigger a zScript #WAITFOR waits with (never saved).</summary>
    public const string WaitForPrefix = "__waitfor_";

    /// <summary>A #WAITFOR's temporary trigger: it still fires while a <c>notrig</c> trigger's script keeps the others off.</summary>
    public static bool IsWaitFor(Trigger t) => t.Transient && t.Name.StartsWith(WaitForPrefix, StringComparison.Ordinal);

    public string Pattern { get; set; } = "";
    public TriggerPatternType PatternType { get; set; } = TriggerPatternType.ZMud;
    public TriggerFlags Flags { get; set; } = TriggerFlags.Default;

    /// <summary>
    /// Type of state 0: <see cref="TriggerConditionType.Pattern"/> for ordinary triggers, <c>Expression</c> for
    /// <c>#TRIGGER (expr)</c>, <c>CommandInput</c> for #ONINPUT, <c>Mxp</c> for #MXPTRIG, <c>Gmcp</c>/<c>Telnet</c> for
    /// protocol triggers, or one of the loop types. (Timed triggers are <see cref="Alarm"/> settings.)
    /// </summary>
    public TriggerConditionType TriggerType { get; set; } = TriggerConditionType.Pattern;

    /// <summary>Parameter of state 0 when <see cref="TriggerType"/> needs one (loop count, telnet option...).</summary>
    public int Param { get; set; }

    /// <summary>cMUD "Line Color" (<c>line=color</c>): the line must start in this colour (name, number or <c>#rrggbb</c>).</summary>
    public string? LineColor { get; set; }

    /// <summary>Extra states (cMUD multi-state triggers). Empty for a plain trigger.</summary>
    public List<TriggerCondition> Conditions { get; private set; } = new();

    public bool Has(TriggerFlags f) => (Flags & f) == f;

    /// <summary>True if state 0 fires on commands being sent (#ONINPUT).</summary>
    public bool IsInputTrigger => TriggerType == TriggerConditionType.CommandInput || Has(TriggerFlags.OnInput);

    protected override void CopyScriptedMembers(ScriptedSetting source)
    {
        var t = (Trigger)source;
        Pattern = t.Pattern;
        PatternType = t.PatternType;
        Flags = t.Flags;
        TriggerType = t.TriggerType;
        Param = t.Param;
        LineColor = t.LineColor;
        Conditions = t.Conditions.Select(c => c.Clone()).ToList();
    }

    protected override void CloneMembers(SettingItem copy, bool newIds) =>
        ((Trigger)copy).Conditions = Conditions.Select(c => c.Clone()).ToList();
}

public enum VariableType
{
    /// <summary>cMUD auto-type: string that behaves as number/list depending on use.</summary>
    Auto,
    /// <summary>cMUD "String (literal)": the value is used as is.</summary>
    String,
    Integer,
    Float,
    /// <summary>"a|b|c" string list.</summary>
    StringList,
    /// <summary>cMUD database variable (key/value table), stored as "key=value|key2=value2".</summary>
    Record,
    /// <summary>azMUD: the value is an expression evaluated each time the variable is read.</summary>
    Expression,
    /// <summary>Holds JSON (e.g. imported GMCP data).</summary>
    Json,
    /// <summary>
    /// cMUD "String (expanded)": <c>@var</c>, <c>%func()</c> and parameters in the value are expanded each time it is
    /// read. A <c>#VARFUNC</c> inline function is an expanded variable called with arguments (see
    /// <see cref="Variable.Parameters"/>).
    /// </summary>
    ExpandedString,
    /// <summary>cMUD COM array (Windows only); the value is kept as text.</summary>
    Array,
    /// <summary>cMUD COM object (Windows only); the value is kept as text.</summary>
    ComObject,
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

    /// <summary>A string list kept sorted (#SORT, XML <c>sorted="1"</c>).</summary>
    public bool Sorted { get; set; }

    /// <summary>Named parameters of a <c>#VARFUNC</c> inline function (package <c>&lt;arglist&gt;</c>), as declared.</summary>
    public List<string> Parameters { get; private set; } = new();

    protected override void CopyMembers(SettingItem source)
    {
        var v = (Variable)source;
        Value = v.Value;
        Type = v.Type;
        DefaultValue = v.DefaultValue;
        UseDefault = v.UseDefault;
        Sorted = v.Sorted;
        Parameters = new List<string>(v.Parameters);
    }

    protected override void CloneMembers(SettingItem copy, bool newIds) => ((Variable)copy).Parameters = new List<string>(Parameters);
}

/// <summary>A user-defined script function (<c>#FUNCTION name($a,$b) {script}</c>, called as <c>@name(args)</c>).</summary>
/// <remarks>The script returns its value with <c>#RETURN</c>/<c>#RESULT</c> (zScript) or <c>return</c> (Lua).</remarks>
public sealed class FunctionSetting : ScriptedSetting
{
    public override SettingKind Kind => SettingKind.Function;

    /// <summary>Named parameters as declared (usually <c>$a</c>); bound to <c>%1..</c> as locals.</summary>
    public List<string> Parameters { get; private set; } = new();

    protected override void CopyScriptedMembers(ScriptedSetting source) =>
        Parameters = new List<string>(((FunctionSetting)source).Parameters);

    protected override void CloneMembers(SettingItem copy, bool newIds) =>
        ((FunctionSetting)copy).Parameters = new List<string>(Parameters);
}

/// <summary>A speed-menu (right-click) item defined with <c>#MENU [id] caption {commands} [class subclass]</c>.</summary>
public sealed class MenuItem : ScriptedSetting
{
    public override SettingKind Kind => SettingKind.Menu;

    /// <summary>Displayed text, expanded when the menu is shown. <c>-</c> is a separator.</summary>
    public string Caption { get; set; } = "";

    /// <summary>Name of a menu class (<see cref="ClassFlags.SubMenu"/>) whose items form this item's submenu.</summary>
    public string? SubMenuClass { get; set; }

    public bool IsSeparator => Caption == "-";

    protected override void CopyScriptedMembers(ScriptedSetting source)
    {
        var m = (MenuItem)source;
        Caption = m.Caption;
        SubMenuClass = m.SubMenuClass;
    }
}

/// <summary>A tab-completion word (<c>#TAB word [value]</c>). <see cref="SettingItem.Name"/> is the word.</summary>
public sealed class TabWord : SettingItem
{
    public override SettingKind Kind => SettingKind.TabWord;

    /// <summary>Optional value substituted when the whole word is typed and Tab is pressed.</summary>
    public string? Value { get; set; }

    protected override void CopyMembers(SettingItem source) => Value = ((TabWord)source).Value;
}

/// <summary>
/// A speedwalk / mapper direction (cMUD Direction setting, <c>#DIR dirchar[revchar] commands [mapdir] [class]</c>, package
/// kind 8). Directions live in classes like other settings, so they can be enabled, disabled and edited; the
/// speedwalker and the mapper use <c>Profile.Active&lt;DirectionSetting&gt;()</c>.
/// </summary>
public sealed class DirectionSetting : SettingItem
{
    public override SettingKind Kind => SettingKind.Direction;

    /// <summary>The single speedwalk character (the setting name), e.g. <c>n</c> or <c>h</c> (stock north-west).</summary>
    public string Character { get => Name; set => Name = value; }

    /// <summary>Speedwalk character of the reverse direction (e.g. <c>s</c> for <c>n</c>), if any.</summary>
    public string? ReverseCharacter { get; set; }

    /// <summary>The mapper direction; null when the direction is not a map direction (cMUD "none").</summary>
    public Direction? MapDirection { get; set; }

    /// <summary>MUD commands for the direction. The first is what speedwalking sends; all are recognised as movement.</summary>
    public List<string> Commands { get; private set; } = new();

    /// <summary>The command speedwalking sends (the first command, or the character itself).</summary>
    public string Command => Commands.Count > 0 ? Commands[0] : Character;

    protected override void CopyMembers(SettingItem source)
    {
        var d = (DirectionSetting)source;
        ReverseCharacter = d.ReverseCharacter;
        MapDirection = d.MapDirection;
        Commands = new List<string>(d.Commands);
    }

    protected override void CloneMembers(SettingItem copy, bool newIds) => ((DirectionSetting)copy).Commands = new List<string>(Commands);

    public override string ToString() => $"#DIR {Character}{ReverseCharacter} {string.Join('|', Commands)} {MapDirection}";
}

/// <summary>
/// A named map location marker (cMUD package kind 14, <c>#LOCATION</c>): referenced from scripts as <c>:name</c> in place
/// of a room (<c>#WALK :Party</c>). <see cref="SettingItem.Name"/> is the location name.
/// </summary>
public sealed class LocationSetting : SettingItem
{
    public override SettingKind Kind => SettingKind.Location;

    /// <summary>The room the marker is on (map room key), or null if unknown.</summary>
    public int? RoomId { get; set; }

    /// <summary>Marker colour. cMUD's default is blue.</summary>
    public RgbColor Color { get; set; } = new(0, 0, 255);

    /// <summary>GUID of the map object (<see cref="ClassObjectType.Map"/> folder) the location belongs to, if any.</summary>
    public string? MapGuid { get; set; }

    protected override void CopyMembers(SettingItem source)
    {
        var l = (LocationSetting)source;
        RoomId = l.RoomId;
        Color = l.Color;
        MapGuid = l.MapGuid;
    }
}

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

    protected override void CopyScriptedMembers(ScriptedSetting source)
    {
        var a = (Alarm)source;
        TimeSpec = a.TimeSpec;
        Temporary = a.Temporary;
    }
}

/// <summary>Macro options (cMUD "Editing Macros").</summary>
[Flags]
public enum MacroOptions
{
    /// <summary>The key's commands are neither sent nor appended (cMUD <c>nosend</c>).</summary>
    None = 0,
    /// <summary>Daisy chain: when the command line is not empty the key is typed into it instead (<c>chain</c>).</summary>
    DaisyChain = 1,
    /// <summary>Send to MUD (default on; <c>nosend</c> clears it).</summary>
    Send = 2,
    /// <summary>Append the commands to the command line instead of executing them (<c>append</c>).</summary>
    Append = 4,
    Default = Send,
}

public sealed class Macro : ScriptedSetting
{
    public override SettingKind Kind => SettingKind.Macro;

    /// <summary>Key chord in zMUD notation, e.g. "F1", "CTRL-A", "ALT-F2", "KEY_PAD8", "SHIFT-F5".</summary>
    public string Key { get => Name; set => Name = value; }

    public MacroOptions Options { get; set; } = MacroOptions.Default;

    public bool Has(MacroOptions o) => (Options & o) == o;

    protected override void CopyScriptedMembers(ScriptedSetting source) => Options = ((Macro)source).Options;
}

/// <summary>cMUD button types (COM <c>cButtonType</c>).</summary>
public enum ButtonType
{
    Push,
    /// <summary>Two-state button: <see cref="Button.OffCaption"/>/<see cref="Button.OffScript"/> are the "off" state.</summary>
    Toggle,
    MultiState,
    /// <summary>A gauge drawn on the button bar (usually a <see cref="Gauge"/> setting).</summary>
    Gauge,
    Separator,
    /// <summary>A button that opens a menu.</summary>
    Menu,
}

/// <summary>
/// A button on the button bar (#BUTTON). Geometry, colours and images are kept in <see cref="SettingItem.Extensions"/>
/// (<c>button.width</c>, <c>button.height</c>, <c>button.color</c>, <c>button.offColor</c>, <c>button.image</c>...).
/// </summary>
public sealed class Button : ScriptedSetting
{
    public override SettingKind Kind => SettingKind.Button;

    public ButtonType Type { get; set; } = ButtonType.Push;

    public string Caption { get; set; } = "";

    /// <summary>For toggle buttons: caption and script used when "off".</summary>
    public string? OffCaption { get; set; }
    public string? OffScript { get; set; }

    /// <summary>A toggle button (<see cref="Type"/> is <see cref="ButtonType.Toggle"/>).</summary>
    public bool IsToggle
    {
        get => Type == ButtonType.Toggle;
        set => Type = value ? ButtonType.Toggle : Type == ButtonType.Toggle ? ButtonType.Push : Type;
    }

    /// <summary>Variable holding the button state (toggle on/off, multi-state index).</summary>
    public string? Variable { get; set; }

    /// <summary>Tooltip text.</summary>
    public string? ToolTip { get; set; }

    /// <summary>
    /// A toggle button's current state (on after a click runs its command; <c>#BUTTON n 0|1</c>). Runtime state, not
    /// saved: the button bar and the scripts share it.
    /// </summary>
    public bool IsOn { get; set; }

    protected override void CopyScriptedMembers(ScriptedSetting source)
    {
        var b = (Button)source;
        Type = b.Type;
        Caption = b.Caption;
        OffCaption = b.OffCaption;
        OffScript = b.OffScript;
        Variable = b.Variable;
        ToolTip = b.ToolTip;
    }
}

/// <summary>
/// Named event handler (#EVENT / cMUD event system, e.g. onConnect, onRoomEnter, GMCP events).
/// <see cref="SettingItem.Name"/> is the handler's optional ID (Lua <c>zs.makeevent</c>, <c>#T+ id</c>); several handlers
/// can share one <see cref="EventName"/>.
/// </summary>
public sealed class EventSetting : ScriptedSetting
{
    public override SettingKind Kind => SettingKind.Event;

    /// <summary>The event handled (<c>onConnect</c>, a <c>#RAISEEVENT</c> name, <c>gmcp.Char.Vitals</c>...).</summary>
    public string EventName { get; set; } = "";

    /// <summary>Parameter names as declared (cMUD "$param1,$param2"), bound to the event arguments by position.</summary>
    public List<string> Parameters { get; private set; } = new();

    protected override void CopyScriptedMembers(ScriptedSetting source)
    {
        var e = (EventSetting)source;
        EventName = e.EventName;
        Parameters = new List<string>(e.Parameters);
    }

    protected override void CloneMembers(SettingItem copy, bool newIds) => ((EventSetting)copy).Parameters = new List<string>(Parameters);
}

/// <summary>zMUD #PATH: a named speedwalk.</summary>
public sealed class PathSetting : SettingItem
{
    public override SettingKind Kind => SettingKind.Path;

    public string Speedwalk { get; set; } = "";

    protected override void CopyMembers(SettingItem source) => Speedwalk = ((PathSetting)source).Speedwalk;
}

/// <summary>
/// A gauge (#GAUGE; cMUD stores gauges as buttons of type Gauge). Colours other than <see cref="Color"/> are kept in
/// <see cref="SettingItem.Extensions"/> (<c>gauge.lowColor</c>, <c>gauge.backColor</c>).
/// </summary>
public sealed class Gauge : SettingItem
{
    public override SettingKind Kind => SettingKind.Gauge;

    public string Caption { get; set; } = "";
    public string ValueExpression { get; set; } = "";
    public string MaxExpression { get; set; } = "";

    /// <summary>Value at or below which the gauge shows its low colour (#GAUGE lowvalue).</summary>
    public string? LowExpression { get; set; }

    public string? Color { get; set; }

    protected override void CopyMembers(SettingItem source)
    {
        var g = (Gauge)source;
        Caption = g.Caption;
        ValueExpression = g.ValueExpression;
        MaxExpression = g.MaxExpression;
        LowExpression = g.LowExpression;
        Color = g.Color;
    }
}

public sealed class StatusBarItem : SettingItem
{
    public override SettingKind Kind => SettingKind.StatusBar;

    public string Expression { get; set; } = "";

    protected override void CopyMembers(SettingItem source) => Expression = ((StatusBarItem)source).Expression;
}
