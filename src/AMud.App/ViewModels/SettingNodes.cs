using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using AMud.Core.Mapping;
using AMud.Core.Model;
using AMud.Core.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>Value lists for the editor combo boxes.</summary>
public static class EnumLists
{
    public static IReadOnlyList<ScriptLanguage> ScriptLanguages { get; } = Enum.GetValues<ScriptLanguage>();
    public static IReadOnlyList<TriggerPatternType> PatternTypes { get; } = Enum.GetValues<TriggerPatternType>();
    public static IReadOnlyList<TriggerConditionType> ConditionTypes { get; } = Enum.GetValues<TriggerConditionType>();
    public static IReadOnlyList<VariableType> VariableTypes { get; } = Enum.GetValues<VariableType>();
    public static IReadOnlyList<ClassObjectType> ClassObjectTypes { get; } = Enum.GetValues<ClassObjectType>();
    public static IReadOnlyList<ButtonType> ButtonTypes { get; } = Enum.GetValues<ButtonType>();

    /// <summary>Map directions for a <see cref="DirectionSetting"/>: "none" (not a map direction) and every <see cref="Direction"/>.</summary>
    public static IReadOnlyList<DirectionChoice> MapDirections { get; } =
        [DirectionChoice.None, .. Enum.GetValues<Direction>().Select(d => new DirectionChoice(d, d.ToString()))];
}

/// <summary>An entry of the map-direction combo box; <see cref="Value"/> null is "none".</summary>
public sealed record DirectionChoice(Direction? Value, string Label)
{
    public static DirectionChoice None { get; } = new(null, "none");

    public static DirectionChoice For(Direction? value) => EnumLists.MapDirections.First(c => c.Value == value);

    public override string ToString() => Label;
}

/// <summary>Helpers for editing string lists as delimited text.</summary>
internal static class ListText
{
    public static string Join(IEnumerable<string> list, char separator) =>
        string.Join(separator == ',' ? ", " : separator.ToString(), list);

    /// <summary>Replaces <paramref name="list"/> with the trimmed, non-empty entries of <paramref name="text"/>; false if unchanged.</summary>
    public static bool Set(List<string> list, string? text, char separator)
    {
        var items = (text ?? "").Split(separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (items.SequenceEqual(list)) return false;
        list.Clear();
        list.AddRange(items);
        return true;
    }
}

/// <summary>
/// A node in the settings tree. Properties write straight through to the Core model and report the edit to the
/// owning <see cref="SettingsEditorViewModel"/>, which notifies the session.
/// </summary>
public abstract class SettingNodeViewModel(SettingItem model, SettingsEditorViewModel owner) : ViewModelBase
{
    private bool _isExpanded;

    public SettingItem Model { get; } = model;
    protected SettingsEditorViewModel Owner { get; } = owner;

    public ClassNodeViewModel? Parent { get; internal set; }

    public SettingKind Kind => Model.Kind;

    public bool IsClass => Model.Kind == SettingKind.Class;

    /// <summary>Child nodes (classes only).</summary>
    public virtual ObservableCollection<SettingNodeViewModel>? Children => null;

    public bool IsExpanded { get => _isExpanded; set => SetProperty(ref _isExpanded, value); }

    /// <summary>
    /// Shown in the tree: false for a class with the cMUD <c>hidden</c> option (<see cref="ClassFlags.Hidden"/>), unless
    /// the editor's "Show hidden" is on. Its contents are hidden with it.
    /// </summary>
    public bool IsShownInTree => Owner.ShowHidden || Model is not ClassFolder { } c || !c.Has(ClassFlags.Hidden);

    /// <summary>
    /// The model changed outside the editor (a script, the command line, an import): re-read it. The label and detail
    /// always refresh; with <paramref name="all"/> every bound property does (skipped for the node being edited).
    /// </summary>
    internal void RefreshFromModel(bool all)
    {
        if (all) OnPropertyChanged(string.Empty);
        else
        {
            OnPropertyChanged(nameof(Label));
            OnPropertyChanged(nameof(Detail));
        }
    }

    internal void RefreshShown()
    {
        OnPropertyChanged(nameof(IsShownInTree));
        if (Children is { } children)
            foreach (var child in children) child.RefreshShown();
    }

    public string Name
    {
        get => Model.Name;
        set { if (SetProperty(Model.Name, value, Model, (m, v) => m.Name = v)) Edited(); }
    }

    public bool Enabled
    {
        get => Model.Enabled;
        set { if (SetProperty(Model.Enabled, value, Model, (m, v) => m.Enabled = v)) Edited(); }
    }

    public decimal? Priority
    {
        get => Model.Priority;
        set { if (SetProperty(Model.Priority, (int)(value ?? 0), Model, (m, v) => m.Priority = v)) Edited(); }
    }

    public string? Comment
    {
        get => Model.Comment;
        set { if (SetProperty(Model.Comment, string.IsNullOrEmpty(value) ? null : value, Model, (m, v) => m.Comment = v)) Edited(); }
    }

    /// <summary>cMUD "Not saved": the setting works for the session but is not persisted.</summary>
    public bool Transient
    {
        get => Model.Transient;
        set { if (SetProperty(Model.Transient, value, Model, (m, v) => m.Transient = v)) Edited(); }
    }

    /// <summary>Main text shown in the tree.</summary>
    public abstract string Label { get; }

    /// <summary>Secondary, dimmed text shown in the tree (script preview, value...).</summary>
    public virtual string Detail => "";

    /// <summary>Short badge text identifying the kind.</summary>
    public string Badge => Kind switch
    {
        SettingKind.Alias => "A",
        SettingKind.Trigger => "T",
        SettingKind.Variable => "V",
        SettingKind.Alarm => "⏱",
        SettingKind.Macro => "K",
        SettingKind.Button => "B",
        SettingKind.Event => "E",
        SettingKind.Path => "P",
        SettingKind.Gauge => "G",
        SettingKind.StatusBar => "S",
        SettingKind.Function => "F",
        SettingKind.Menu => "M",
        SettingKind.TabWord => "⇥",
        SettingKind.Direction => "D",
        SettingKind.Location => "L",
        _ => "",
    };

    public virtual string KindName => Kind switch
    {
        SettingKind.Class => "Class folder",
        SettingKind.Macro => "Macro (key)",
        SettingKind.Event => "Event handler",
        SettingKind.StatusBar => "Status bar item",
        SettingKind.Menu => "Menu item",
        SettingKind.TabWord => "Tab word",
        SettingKind.Location => "Location marker",
        var k => k.ToString(),
    };

    public string ClassPath => Model.ClassPath.Length == 0 ? "(root)" : Model.ClassPath;

    protected void Edited()
    {
        OnPropertyChanged(nameof(Label));
        OnPropertyChanged(nameof(Detail));
        Owner.OnItemEdited(this);
    }

    protected static string Preview(string? script)
    {
        if (string.IsNullOrEmpty(script)) return "";
        var s = script.ReplaceLineEndings(" ⏎ ");
        return s.Length > 60 ? s[..60] + "…" : s;
    }

    public static SettingNodeViewModel Create(SettingItem item, SettingsEditorViewModel owner) => item switch
    {
        ClassFolder c => new ClassNodeViewModel(c, owner),
        Alias a => new AliasNodeViewModel(a, owner),
        Trigger t => new TriggerNodeViewModel(t, owner),
        Variable v => new VariableNodeViewModel(v, owner),
        Alarm al => new AlarmNodeViewModel(al, owner),
        Macro m => new MacroNodeViewModel(m, owner),
        Button b => new ButtonNodeViewModel(b, owner),
        EventSetting e => new EventNodeViewModel(e, owner),
        PathSetting p => new PathNodeViewModel(p, owner),
        Gauge g => new GaugeNodeViewModel(g, owner),
        StatusBarItem s => new StatusBarNodeViewModel(s, owner),
        FunctionSetting f => new FunctionNodeViewModel(f, owner),
        MenuItem mi => new MenuItemNodeViewModel(mi, owner),
        TabWord tw => new TabWordNodeViewModel(tw, owner),
        DirectionSetting d => new DirectionNodeViewModel(d, owner),
        LocationSetting l => new LocationNodeViewModel(l, owner),
        _ => throw new NotSupportedException(item.GetType().Name),
    };
}

public sealed class ClassNodeViewModel : SettingNodeViewModel
{
    public ClassNodeViewModel(ClassFolder folder, SettingsEditorViewModel owner) : base(folder, owner)
    {
        Folder = folder;
        Children = [];
        foreach (var child in folder.Children)
        {
            var node = Create(child, owner);
            node.Parent = this;
            Children.Add(node);
        }
    }

    public ClassFolder Folder { get; }

    public override ObservableCollection<SettingNodeViewModel> Children { get; }

    public override string Label => Name.Length == 0 ? "(unnamed class)" : Name;

    public override string Detail => Children.Count == 0 ? "" : $"{Children.Count}";

    public override string KindName => Folder.ObjectType switch
    {
        ClassObjectType.Window => "Window",
        ClassObjectType.Module => "Module",
        ClassObjectType.Map => "Map object",
        _ => "Class folder",
    };

    public bool EnableOnConnect { get => Has(ClassFlags.EnableOnConnect); set => SetFlag(ClassFlags.EnableOnConnect, value); }
    public bool DisableOnConnect { get => Has(ClassFlags.DisableOnConnect); set => SetFlag(ClassFlags.DisableOnConnect, value); }
    public bool Remove { get => Has(ClassFlags.Remove); set => SetFlag(ClassFlags.Remove, value); }
    public bool Hidden
    {
        get => Has(ClassFlags.Hidden);
        set
        {
            SetFlag(ClassFlags.Hidden, value);
            OnPropertyChanged(nameof(IsShownInTree));
        }
    }
    public bool SubMenu { get => Has(ClassFlags.SubMenu); set => SetFlag(ClassFlags.SubMenu, value); }
    public bool SetDefault { get => Has(ClassFlags.SetDefault); set => SetFlag(ClassFlags.SetDefault, value); }

    /// <summary>Class folder, window, module or map object.</summary>
    public ClassObjectType ObjectType
    {
        get => Folder.ObjectType;
        set
        {
            if (!SetProperty(Folder.ObjectType, value, Folder, (m, v) => m.ObjectType = v)) return;
            OnPropertyChanged(nameof(IsModule));
            OnPropertyChanged(nameof(KindName));
            Edited();
        }
    }

    /// <summary>Shortcut for <see cref="ObjectType"/> == <see cref="ClassObjectType.Module"/>.</summary>
    public bool IsModule
    {
        get => Folder.ObjectType == ClassObjectType.Module;
        set => ObjectType = value ? ClassObjectType.Module : Folder.ObjectType == ClassObjectType.Module ? ClassObjectType.Class : Folder.ObjectType;
    }

    public string OnEnableScript
    {
        get => Folder.OnEnableScript;
        set { if (SetProperty(Folder.OnEnableScript, value ?? "", Folder, (m, v) => m.OnEnableScript = v)) Edited(); }
    }

    public string OnDisableScript
    {
        get => Folder.OnDisableScript;
        set { if (SetProperty(Folder.OnDisableScript, value ?? "", Folder, (m, v) => m.OnDisableScript = v)) Edited(); }
    }

    /// <summary>Language of the OnEnable/OnDisable scripts.</summary>
    public ScriptLanguage ScriptLanguage
    {
        get => Folder.ScriptLanguage;
        set { if (SetProperty(Folder.ScriptLanguage, value, Folder, (m, v) => m.ScriptLanguage = v)) Edited(); }
    }

    internal void ChildrenChanged() => OnPropertyChanged(nameof(Detail));

    private bool Has(ClassFlags f) => (Folder.Flags & f) == f;

    private void SetFlag(ClassFlags f, bool on, [CallerMemberName] string? property = null)
    {
        var flags = on ? Folder.Flags | f : Folder.Flags & ~f;
        if (SetProperty(Folder.Flags, flags, Folder, (m, v) => m.Flags = v, property)) Edited();
    }
}

public abstract class ScriptedNodeViewModel(ScriptedSetting model, SettingsEditorViewModel owner) : SettingNodeViewModel(model, owner)
{
    private readonly ScriptedSetting _model = model;

    public string Script
    {
        get => _model.Script;
        set { if (SetProperty(_model.Script, value, _model, (m, v) => m.Script = v)) Edited(); }
    }

    public ScriptLanguage Language
    {
        get => _model.Language;
        set { if (SetProperty(_model.Language, value, _model, (m, v) => m.Language = v)) Edited(); }
    }

    public override string Detail => Preview(Script);
}

public sealed class AliasNodeViewModel(Alias model, SettingsEditorViewModel owner) : ScriptedNodeViewModel(model, owner)
{
    public override string Label => Name.Length == 0 ? "(unnamed alias)" : Name;

    public bool IsRegex
    {
        get => model.IsRegex;
        set { if (SetProperty(model.IsRegex, value, model, (m, v) => m.IsRegex = v)) Edited(); }
    }

    /// <summary>Comma-separated named parameters ($target, $n).</summary>
    public string ParametersText
    {
        get => ListText.Join(model.Parameters, ',');
        set { if (ListText.Set(model.Parameters, value, ',')) { OnPropertyChanged(); Edited(); } }
    }

    /// <summary>zMUD "Auto append": unused arguments are appended to the expansion.</summary>
    public bool AutoAppend
    {
        get => model.AutoAppend;
        set { if (SetProperty(model.AutoAppend, value, model, (m, v) => m.AutoAppend = v)) Edited(); }
    }

    /// <summary>cMUD "Parse arguments"; off passes the arguments as one unparsed string.</summary>
    public bool ParseArguments
    {
        get => model.ParseArguments;
        set { if (SetProperty(model.ParseArguments, value, model, (m, v) => m.ParseArguments = v)) Edited(); }
    }
}

public sealed partial class TriggerNodeViewModel : ScriptedNodeViewModel
{
    private readonly Trigger _model;

    public TriggerNodeViewModel(Trigger model, SettingsEditorViewModel owner) : base(model, owner)
    {
        _model = model;
        Conditions = new ObservableCollection<TriggerConditionViewModel>(
            model.Conditions.Select((c, i) => new TriggerConditionViewModel(c, i + 1, Edited)));
    }

    public override string Label => _model.Pattern.Length > 0 ? _model.Pattern : Name.Length > 0 ? Name : "(empty pattern)";

    public string Pattern
    {
        get => _model.Pattern;
        set { if (SetProperty(_model.Pattern, value, _model, (m, v) => m.Pattern = v)) Edited(); }
    }

    public TriggerPatternType PatternType
    {
        get => _model.PatternType;
        set { if (SetProperty(_model.PatternType, value, _model, (m, v) => m.PatternType = v)) Edited(); }
    }

    /// <summary>Type of state 0. Choosing <see cref="TriggerConditionType.CommandInput"/> also sets the On input flag.</summary>
    public TriggerConditionType TriggerType
    {
        get => _model.TriggerType;
        set
        {
            if (!SetProperty(_model.TriggerType, value, _model, (m, v) => m.TriggerType = v)) return;
            if (value == TriggerConditionType.CommandInput && !Has(TriggerFlags.OnInput)) OnInput = true;
            Edited();
        }
    }

    /// <summary>State-0 parameter (loop count, telnet option...), depending on <see cref="TriggerType"/>.</summary>
    public decimal? Param
    {
        get => _model.Param;
        set { if (SetProperty(_model.Param, (int)(value ?? 0), _model, (m, v) => m.Param = v)) Edited(); }
    }

    /// <summary>cMUD "Line Color": the line must start in this colour (name, number or #rrggbb). Empty = any.</summary>
    public string? LineColor
    {
        get => _model.LineColor;
        set { if (SetProperty(_model.LineColor, string.IsNullOrWhiteSpace(value) ? null : value.Trim(), _model, (m, v) => m.LineColor = v)) Edited(); }
    }

    public bool OnLine { get => Has(TriggerFlags.OnLine); set => SetFlag(TriggerFlags.OnLine, value); }
    public bool OnPrompt { get => Has(TriggerFlags.OnPrompt); set => SetFlag(TriggerFlags.OnPrompt, value); }
    public bool OnInput { get => Has(TriggerFlags.OnInput); set => SetFlag(TriggerFlags.OnInput, value); }
    public bool CaseSensitive { get => Has(TriggerFlags.CaseSensitive); set => SetFlag(TriggerFlags.CaseSensitive, value); }
    public bool MatchColor { get => Has(TriggerFlags.MatchColor); set => SetFlag(TriggerFlags.MatchColor, value); }
    public bool RepeatMatches { get => Has(TriggerFlags.RepeatMatches); set => SetFlag(TriggerFlags.RepeatMatches, value); }
    public bool StopFurther { get => Has(TriggerFlags.StopFurther); set => SetFlag(TriggerFlags.StopFurther, value); }
    public bool Temporary { get => Has(TriggerFlags.Temporary); set => SetFlag(TriggerFlags.Temporary, value); }
    public bool Verbatim { get => Has(TriggerFlags.Verbatim); set => SetFlag(TriggerFlags.Verbatim, value); }

    /// <summary>cMUD "Trigger on trigger": the inverse of <see cref="TriggerFlags.NoTriggerOnTrigger"/>.</summary>
    public bool TriggerOnTrigger { get => !Has(TriggerFlags.NoTriggerOnTrigger); set => SetFlag(TriggerFlags.NoTriggerOnTrigger, !value); }

    /// <summary>Additional states (cMUD multi-state triggers); state 0 is the trigger itself.</summary>
    public ObservableCollection<TriggerConditionViewModel> Conditions { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveConditionCommand))]
    public partial TriggerConditionViewModel? SelectedCondition { get; set; }

    [RelayCommand]
    private void AddCondition()
    {
        var condition = new TriggerCondition();
        _model.Conditions.Add(condition);
        var vm = new TriggerConditionViewModel(condition, Conditions.Count + 1, Edited);
        Conditions.Add(vm);
        SelectedCondition = vm;
        Edited();
    }

    private bool HasSelectedCondition() => SelectedCondition is not null;

    [RelayCommand(CanExecute = nameof(HasSelectedCondition))]
    private void RemoveCondition()
    {
        if (SelectedCondition is not { } vm) return;
        _model.Conditions.Remove(vm.Model);
        Conditions.Remove(vm);
        for (var i = 0; i < Conditions.Count; i++) Conditions[i].State = i + 1;
        SelectedCondition = Conditions.LastOrDefault();
        Edited();
    }

    private bool Has(TriggerFlags f) => (_model.Flags & f) == f;

    private void SetFlag(TriggerFlags f, bool on, [CallerMemberName] string? property = null)
    {
        var flags = on ? _model.Flags | f : _model.Flags & ~f;
        if (SetProperty(_model.Flags, flags, _model, (m, v) => m.Flags = v, property)) Edited();
    }
}

public sealed class TriggerConditionViewModel(TriggerCondition model, int state, Action edited) : ViewModelBase
{
    private int _state = state;

    public TriggerCondition Model { get; } = model;

    public int State
    {
        get => _state;
        set { if (SetProperty(ref _state, value)) OnPropertyChanged(nameof(Summary)); }
    }

    public string Summary => $"State {State}: {Model.ConditionType}" + (Model.Pattern.Length > 0 ? $" — {Model.Pattern}" : "");

    public string Pattern
    {
        get => Model.Pattern;
        set { if (SetProperty(Model.Pattern, value, Model, (m, v) => m.Pattern = v)) Changed(); }
    }

    public TriggerPatternType PatternType
    {
        get => Model.PatternType;
        set { if (SetProperty(Model.PatternType, value, Model, (m, v) => m.PatternType = v)) Changed(); }
    }

    public TriggerConditionType ConditionType
    {
        get => Model.ConditionType;
        set { if (SetProperty(Model.ConditionType, value, Model, (m, v) => m.ConditionType = v)) Changed(); }
    }

    public decimal? Param
    {
        get => Model.Param;
        set { if (SetProperty(Model.Param, (int)(value ?? 0), Model, (m, v) => m.Param = v)) Changed(); }
    }

    /// <summary>cMUD "Line Color" of this state. Empty = any.</summary>
    public string? LineColor
    {
        get => Model.LineColor;
        set { if (SetProperty(Model.LineColor, string.IsNullOrWhiteSpace(value) ? null : value.Trim(), Model, (m, v) => m.LineColor = v)) Changed(); }
    }

    public string Script
    {
        get => Model.Script;
        set { if (SetProperty(Model.Script, value, Model, (m, v) => m.Script = v)) Changed(); }
    }

    public ScriptLanguage Language
    {
        get => Model.Language;
        set { if (SetProperty(Model.Language, value, Model, (m, v) => m.Language = v)) Changed(); }
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(Summary));
        edited();
    }
}

public sealed class VariableNodeViewModel(Variable model, SettingsEditorViewModel owner) : SettingNodeViewModel(model, owner)
{
    public override string Label => Name.Length == 0 ? "(unnamed variable)" : Name;
    public override string Detail => Preview(model.Value);

    public string Value
    {
        get => model.Value;
        set { if (SetProperty(model.Value, value, model, (m, v) => m.Value = v)) Edited(); }
    }

    public VariableType Type
    {
        get => model.Type;
        set { if (SetProperty(model.Type, value, model, (m, v) => m.Type = v)) Edited(); }
    }

    public string? DefaultValue
    {
        get => model.DefaultValue;
        set { if (SetProperty(model.DefaultValue, value, model, (m, v) => m.DefaultValue = v)) Edited(); }
    }

    public bool UseDefault
    {
        get => model.UseDefault;
        set { if (SetProperty(model.UseDefault, value, model, (m, v) => m.UseDefault = v)) Edited(); }
    }

    /// <summary>A string list kept sorted.</summary>
    public bool Sorted
    {
        get => model.Sorted;
        set { if (SetProperty(model.Sorted, value, model, (m, v) => m.Sorted = v)) Edited(); }
    }

    /// <summary>Comma-separated parameters of a #VARFUNC inline function ($a, $b).</summary>
    public string ParametersText
    {
        get => ListText.Join(model.Parameters, ',');
        set { if (ListText.Set(model.Parameters, value, ',')) { OnPropertyChanged(); Edited(); } }
    }
}

public sealed class AlarmNodeViewModel(Alarm model, SettingsEditorViewModel owner) : ScriptedNodeViewModel(model, owner)
{
    public override string Label => model.TimeSpec.Length > 0 ? model.TimeSpec + (Name.Length > 0 ? $" ({Name})" : "") : Name;

    public string TimeSpec
    {
        get => model.TimeSpec;
        set { if (SetProperty(model.TimeSpec, value, model, (m, v) => m.TimeSpec = v)) Edited(); }
    }

    public bool Temporary
    {
        get => model.Temporary;
        set { if (SetProperty(model.Temporary, value, model, (m, v) => m.Temporary = v)) Edited(); }
    }
}

public sealed class MacroNodeViewModel(Macro model, SettingsEditorViewModel owner) : ScriptedNodeViewModel(model, owner)
{
    public override string Label => model.Key.Length == 0 ? "(no key)" : model.Key;

    /// <summary>Key in zMUD notation; <see cref="SettingItem.Name"/> is the key for macros.</summary>
    public string Key
    {
        get => model.Key;
        set
        {
            if (!SetProperty(model.Key, value, model, (m, v) => m.Key = v)) return;
            OnPropertyChanged(nameof(Name));
            Edited();
        }
    }

    /// <summary>Send the commands to the MUD (cleared = cMUD <c>nosend</c>).</summary>
    public bool Send { get => model.Has(MacroOptions.Send); set => SetOption(MacroOptions.Send, value); }

    /// <summary>Append the commands to the command line instead of executing them.</summary>
    public bool Append { get => model.Has(MacroOptions.Append); set => SetOption(MacroOptions.Append, value); }

    /// <summary>Daisy chain: when the command line is not empty the key is typed into it instead.</summary>
    public bool DaisyChain { get => model.Has(MacroOptions.DaisyChain); set => SetOption(MacroOptions.DaisyChain, value); }

    private void SetOption(MacroOptions o, bool on, [CallerMemberName] string? property = null)
    {
        var options = on ? model.Options | o : model.Options & ~o;
        if (SetProperty(model.Options, options, model, (m, v) => m.Options = v, property)) Edited();
    }
}

public sealed class ButtonNodeViewModel(Button model, SettingsEditorViewModel owner) : ScriptedNodeViewModel(model, owner)
{
    public override string Label => model.Caption.Length > 0 ? model.Caption : Name.Length > 0 ? Name : "(no caption)";

    public string Caption
    {
        get => model.Caption;
        set { if (SetProperty(model.Caption, value, model, (m, v) => m.Caption = v)) Edited(); }
    }

    public ButtonType Type
    {
        get => model.Type;
        set
        {
            if (!SetProperty(model.Type, value, model, (m, v) => m.Type = v)) return;
            OnPropertyChanged(nameof(IsToggle));
            Edited();
        }
    }

    /// <summary>Derived from <see cref="Type"/>.</summary>
    public bool IsToggle
    {
        get => model.IsToggle;
        set
        {
            if (!SetProperty(model.IsToggle, value, model, (m, v) => m.IsToggle = v)) return;
            OnPropertyChanged(nameof(Type));
            Edited();
        }
    }

    /// <summary>Variable holding the button state (toggle on/off, multi-state index).</summary>
    public string? Variable
    {
        get => model.Variable;
        set { if (SetProperty(model.Variable, string.IsNullOrEmpty(value) ? null : value, model, (m, v) => m.Variable = v)) Edited(); }
    }

    public string? ToolTip
    {
        get => model.ToolTip;
        set { if (SetProperty(model.ToolTip, string.IsNullOrEmpty(value) ? null : value, model, (m, v) => m.ToolTip = v)) Edited(); }
    }

    public string? OffCaption
    {
        get => model.OffCaption;
        set { if (SetProperty(model.OffCaption, value, model, (m, v) => m.OffCaption = v)) Edited(); }
    }

    public string? OffScript
    {
        get => model.OffScript;
        set { if (SetProperty(model.OffScript, value, model, (m, v) => m.OffScript = v)) Edited(); }
    }
}

public sealed class EventNodeViewModel(EventSetting model, SettingsEditorViewModel owner) : ScriptedNodeViewModel(model, owner)
{
    /// <summary>The event name, followed by the handler ID when there is one.</summary>
    public override string Label =>
        (model.EventName.Length == 0 ? "(no event)" : model.EventName) + (Name.Length > 0 ? $" ({Name})" : "");

    /// <summary>The event handled; <see cref="SettingNodeViewModel.Name"/> is the handler's optional ID.</summary>
    public string EventName
    {
        get => model.EventName;
        set { if (SetProperty(model.EventName, value ?? "", model, (m, v) => m.EventName = v)) Edited(); }
    }

    /// <summary>Comma-separated parameter names ($param1,$param2).</summary>
    public string ParametersText
    {
        get => ListText.Join(model.Parameters, ',');
        set { if (ListText.Set(model.Parameters, value, ',')) { OnPropertyChanged(); Edited(); } }
    }
}

public sealed class PathNodeViewModel(PathSetting model, SettingsEditorViewModel owner) : SettingNodeViewModel(model, owner)
{
    public override string Label => Name.Length == 0 ? "(unnamed path)" : Name;
    public override string Detail => Preview(model.Speedwalk);

    public string Speedwalk
    {
        get => model.Speedwalk;
        set { if (SetProperty(model.Speedwalk, value, model, (m, v) => m.Speedwalk = v)) Edited(); }
    }
}

public sealed class GaugeNodeViewModel(Gauge model, SettingsEditorViewModel owner) : SettingNodeViewModel(model, owner)
{
    public override string Label => model.Caption.Length > 0 ? model.Caption : Name;

    public string Caption
    {
        get => model.Caption;
        set { if (SetProperty(model.Caption, value, model, (m, v) => m.Caption = v)) Edited(); }
    }

    public string ValueExpression
    {
        get => model.ValueExpression;
        set { if (SetProperty(model.ValueExpression, value, model, (m, v) => m.ValueExpression = v)) Edited(); }
    }

    public string MaxExpression
    {
        get => model.MaxExpression;
        set { if (SetProperty(model.MaxExpression, value, model, (m, v) => m.MaxExpression = v)) Edited(); }
    }

    /// <summary>Value at or below which the gauge shows its low colour.</summary>
    public string? LowExpression
    {
        get => model.LowExpression;
        set { if (SetProperty(model.LowExpression, string.IsNullOrEmpty(value) ? null : value, model, (m, v) => m.LowExpression = v)) Edited(); }
    }

    public string? Color
    {
        get => model.Color;
        set { if (SetProperty(model.Color, value, model, (m, v) => m.Color = v)) Edited(); }
    }
}

public sealed class StatusBarNodeViewModel(StatusBarItem model, SettingsEditorViewModel owner) : SettingNodeViewModel(model, owner)
{
    public override string Label => Name.Length == 0 ? "(status item)" : Name;
    public override string Detail => Preview(model.Expression);

    public string Expression
    {
        get => model.Expression;
        set { if (SetProperty(model.Expression, value, model, (m, v) => m.Expression = v)) Edited(); }
    }
}

public sealed class FunctionNodeViewModel(FunctionSetting model, SettingsEditorViewModel owner) : ScriptedNodeViewModel(model, owner)
{
    public override string Label => Name.Length == 0 ? "(unnamed function)" : Name;

    /// <summary>Comma-separated named parameters ($a, $b).</summary>
    public string ParametersText
    {
        get => ListText.Join(model.Parameters, ',');
        set { if (ListText.Set(model.Parameters, value, ',')) { OnPropertyChanged(); Edited(); } }
    }
}

public sealed class MenuItemNodeViewModel(MenuItem model, SettingsEditorViewModel owner) : ScriptedNodeViewModel(model, owner)
{
    public override string Label =>
        model.IsSeparator ? "──── (separator)" : model.Caption.Length > 0 ? model.Caption : Name.Length > 0 ? Name : "(no caption)";

    /// <summary>Displayed text (expanded when the menu is shown); "-" is a separator.</summary>
    public string Caption
    {
        get => model.Caption;
        set { if (SetProperty(model.Caption, value ?? "", model, (m, v) => m.Caption = v)) Edited(); }
    }

    /// <summary>Name of the menu class whose items form this item's submenu.</summary>
    public string? SubMenuClass
    {
        get => model.SubMenuClass;
        set { if (SetProperty(model.SubMenuClass, string.IsNullOrWhiteSpace(value) ? null : value.Trim(), model, (m, v) => m.SubMenuClass = v)) Edited(); }
    }
}

public sealed class TabWordNodeViewModel(TabWord model, SettingsEditorViewModel owner) : SettingNodeViewModel(model, owner)
{
    public override string Label => Name.Length == 0 ? "(no word)" : Name;
    public override string Detail => Preview(model.Value);

    /// <summary>Optional value substituted when the whole word is typed and Tab is pressed.</summary>
    public string? Value
    {
        get => model.Value;
        set { if (SetProperty(model.Value, string.IsNullOrEmpty(value) ? null : value, model, (m, v) => m.Value = v)) Edited(); }
    }
}

public sealed class DirectionNodeViewModel(DirectionSetting model, SettingsEditorViewModel owner) : SettingNodeViewModel(model, owner)
{
    public override string Label =>
        (model.Character.Length == 0 ? "(no character)" : model.Character) +
        (string.IsNullOrEmpty(model.ReverseCharacter) ? "" : " ⇄ " + model.ReverseCharacter);

    public override string Detail =>
        Preview(ListText.Join(model.Commands, '|') + (model.MapDirection is { } d ? $" · {d}" : ""));

    /// <summary>The speedwalk character; <see cref="SettingItem.Name"/> is the character for directions.</summary>
    public string Character
    {
        get => model.Character;
        set
        {
            if (!SetProperty(model.Character, value ?? "", model, (m, v) => m.Character = v)) return;
            OnPropertyChanged(nameof(Name));
            Edited();
        }
    }

    public string? ReverseCharacter
    {
        get => model.ReverseCharacter;
        set { if (SetProperty(model.ReverseCharacter, string.IsNullOrWhiteSpace(value) ? null : value.Trim(), model, (m, v) => m.ReverseCharacter = v)) Edited(); }
    }

    /// <summary>The mapper direction; <see cref="DirectionChoice.None"/> when it is not a map direction.</summary>
    public DirectionChoice MapDirection
    {
        get => DirectionChoice.For(model.MapDirection);
        set { if (SetProperty(model.MapDirection, value?.Value, model, (m, v) => m.MapDirection = v)) Edited(); }
    }

    /// <summary>'|'-separated MUD commands; the first is what speedwalking sends.</summary>
    public string CommandsText
    {
        get => ListText.Join(model.Commands, '|');
        set { if (ListText.Set(model.Commands, value, '|')) { OnPropertyChanged(); Edited(); } }
    }
}

public sealed class LocationNodeViewModel(LocationSetting model, SettingsEditorViewModel owner) : SettingNodeViewModel(model, owner)
{
    public override string Label => Name.Length == 0 ? "(unnamed location)" : Name;
    public override string Detail => model.RoomId is { } id ? $"room {id}" : "";

    /// <summary>Map room key; empty = unknown.</summary>
    public decimal? RoomId
    {
        get => model.RoomId;
        set { if (SetProperty(model.RoomId, value is { } id ? (int)id : null, model, (m, v) => m.RoomId = v)) Edited(); }
    }

    /// <summary>Marker colour as #rrggbb. Text that is not a colour is ignored.</summary>
    public string ColorText
    {
        get => model.Color.ToHex();
        set
        {
            if (!TryParseColor(value, out var color)) return;
            if (SetProperty(model.Color, color, model, (m, v) => m.Color = v)) Edited();
        }
    }

    /// <summary>GUID of the map object the location belongs to; empty = none.</summary>
    public string? MapGuid
    {
        get => model.MapGuid;
        set { if (SetProperty(model.MapGuid, string.IsNullOrWhiteSpace(value) ? null : value.Trim(), model, (m, v) => m.MapGuid = v)) Edited(); }
    }

    internal static bool TryParseColor(string? text, out RgbColor color)
    {
        color = default;
        var hex = (text ?? "").Trim().TrimStart('#');
        if (hex.Length is not (3 or 6) || !hex.All(Uri.IsHexDigit)) return false;
        color = RgbColor.FromHex(hex);
        return true;
    }
}
