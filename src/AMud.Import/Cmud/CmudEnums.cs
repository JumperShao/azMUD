namespace AMud.Import.Cmud;

/// <summary>cMUD <c>settings.kind</c> codes (COM <c>cobj*</c> enum, see docs/formats/cmud-package-pkg.md §3).</summary>
public enum CmudKind
{
    /// <summary>Module, window or map object: package-root containers.</summary>
    Object = 0,
    /// <summary>Class folder.</summary>
    Class = 1,
    /// <summary>Alias.</summary>
    Alias = 2,
    /// <summary>Variable.</summary>
    Variable = 3,
    /// <summary>Path (named speedwalk). No sample; inferred.</summary>
    Path = 4,
    /// <summary>Trigger of any type (pattern, alarm, command input, expression...).</summary>
    Trigger = 5,
    /// <summary>Macro (key binding).</summary>
    Macro = 6,
    /// <summary>Button (push, toggle, multi-state, gauge, separator, menu). No sample.</summary>
    Button = 7,
    /// <summary>Speedwalk/mapper direction.</summary>
    Direction = 8,
    /// <summary>Speed-menu item. No sample.</summary>
    Menu = 9,
    /// <summary>Tab-completion word. No sample.</summary>
    TabWord = 10,
    /// <summary>Status-bar item. No sample.</summary>
    Status = 11,
    /// <summary>Event handler.</summary>
    Event = 12,
    /// <summary>Probably a user function (#FUNCTION). Unverified.</summary>
    Function = 13,
    /// <summary>Map location object (named map position marker).</summary>
    Location = 14,
}

/// <summary>cMUD trigger state types (<c>settings.subkind</c> of kind 5; COM <c>cTrigStateType</c>).</summary>
public enum CmudTriggerStateType
{
    /// <summary>Normal pattern trigger (default).</summary>
    Pattern = 0,
    /// <summary>Expression trigger: fires when the expression becomes true.</summary>
    Expression = 1,
    /// <summary>Alarm (timer): the pattern is a time spec.</summary>
    Alarm = 2,
    /// <summary>Command input trigger (#ONINPUT).</summary>
    CommandInput = 3,
    /// <summary>Skip N lines, then match.</summary>
    SkipLines = 4,
    /// <summary>Wait N milliseconds, then match.</summary>
    Wait = 5,
    /// <summary>Fire on the next N matches.</summary>
    LoopPattern = 6,
    /// <summary>Fire on any match within the next N lines.</summary>
    LoopLines = 7,
    /// <summary>Fire while an expression is true, up to N times.</summary>
    LoopExpression = 8,
    /// <summary>Fire for each match within N milliseconds.</summary>
    Duration = 9,
    /// <summary>Advanced only by #SET.</summary>
    Manual = 10,
    /// <summary>Pattern must match within N lines.</summary>
    WithinLines = 11,
    /// <summary>MXP tag trigger (#MXPTRIG).</summary>
    Mxp = 12,
    /// <summary>Regular expression (zMUD-era COM type).</summary>
    Regex = 13,
    /// <summary>Re-test the line that matched the previous state.</summary>
    Reparse = 14,
}

/// <summary>cMUD variable types (<c>settings.subkind</c> of kind 3), in the order of the help page "Editing Variables".</summary>
public enum CmudVariableType
{
    /// <summary>AutoType.</summary>
    Auto = 0,
    /// <summary>Integer.</summary>
    Integer = 1,
    /// <summary>String, expanded when used.</summary>
    ExpandedString = 2,
    /// <summary>String, literal.</summary>
    LiteralString = 3,
    /// <summary>String list (<c>a|b|c</c>).</summary>
    StringList = 4,
    /// <summary>Database record / table (<c>key=value|key=value</c>).</summary>
    Record = 5,
    /// <summary>COM array.</summary>
    Array = 6,
    /// <summary>Floating point.</summary>
    Float = 7,
    /// <summary>COM object.</summary>
    ComObject = 8,
}

/// <summary>What a kind-0 package-root object is.</summary>
public enum CmudObjectType
{
    /// <summary>A window (the main session window or a child/docked window).</summary>
    Window,
    /// <summary>A module (library container, shared across windows).</summary>
    Module,
    /// <summary>A map object: a <c>kind=0</c> row with <c>&lt;mapdb&gt;</c> in its options.</summary>
    Map,
}

/// <summary>cMUD button types (COM <c>cButtonType</c>). Probably stored in <c>subkind</c>; unverified.</summary>
public enum CmudButtonType
{
    /// <summary>Push button.</summary>
    Push = 0,
    /// <summary>Toggle (two-state) button.</summary>
    Toggle = 1,
    /// <summary>Multi-state button.</summary>
    MultiState = 2,
    /// <summary>Gauge.</summary>
    Gauge = 3,
    /// <summary>Separator.</summary>
    Separator = 4,
    /// <summary>Menu button.</summary>
    Menu = 5,
}

/// <summary>
/// Macro options. The bit values mirror the pkg <c>opt</c> column as far as they are inferred:
/// <see cref="Send"/> (2) is set on every sample, <see cref="DaisyChain"/> (1) on the stock keypad macros.
/// <see cref="Append"/> (4) is UNVERIFIED.
/// </summary>
[Flags]
public enum CmudMacroOptions
{
    /// <summary>No options (the key does not send; cMUD's "nosend").</summary>
    None = 0,
    /// <summary>Daisy chain (#KEY option <c>chain</c>). INFERRED bit 0.</summary>
    DaisyChain = 1,
    /// <summary>Send to MUD (default on; #KEY option <c>nosend</c> clears it). INFERRED bit 1.</summary>
    Send = 2,
    /// <summary>Append to the command line (#KEY option <c>append</c>). UNVERIFIED bit 2.</summary>
    Append = 4,
}

/// <summary>
/// Class folder options, in the order of the <c>#CLASS name {options}</c> keyword list. Only bit 0 (<see cref="Enable"/>)
/// is backed by samples (INFERRED); the other bit positions are UNVERIFIED guesses that follow the keyword order.
/// </summary>
[Flags]
public enum CmudClassOptions
{
    /// <summary>No options.</summary>
    None = 0,
    /// <summary><c>enable</c>: enable the class when connecting.</summary>
    Enable = 1,
    /// <summary><c>disable</c>: disable the class when connecting.</summary>
    Disable = 2,
    /// <summary><c>remove</c>: do not load inherited settings in this class.</summary>
    Remove = 4,
    /// <summary><c>hidden</c>.</summary>
    Hidden = 8,
    /// <summary><c>menu</c>: sub-menu class.</summary>
    Menu = 16,
    /// <summary><c>setdef</c>: default class while executing.</summary>
    SetDefault = 32,
}

/// <summary>Mapper direction codes (COM <c>cMapDirType</c>, same as the map's <c>ExitTbl.DirType</c>).</summary>
public enum MapDirection
{
    /// <summary>North.</summary>
    North = 0,
    /// <summary>North-east.</summary>
    NorthEast = 1,
    /// <summary>East.</summary>
    East = 2,
    /// <summary>South-east.</summary>
    SouthEast = 3,
    /// <summary>South.</summary>
    South = 4,
    /// <summary>South-west.</summary>
    SouthWest = 5,
    /// <summary>West.</summary>
    West = 6,
    /// <summary>North-west.</summary>
    NorthWest = 7,
    /// <summary>Up.</summary>
    Up = 8,
    /// <summary>Down.</summary>
    Down = 9,
    /// <summary>Other (non-compass exit).</summary>
    Other = 10,
    /// <summary>None: not a mapper direction.</summary>
    None = 11,
}
