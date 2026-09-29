using System.Collections.ObjectModel;
using AMud.Core.Model;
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
        _ => "",
    };

    public string KindName => Kind switch
    {
        SettingKind.Class => "Class folder",
        SettingKind.Macro => "Macro (key)",
        SettingKind.Event => "Event handler",
        SettingKind.StatusBar => "Status bar item",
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

    public bool EnableOnConnect { get => Has(ClassFlags.EnableOnConnect); set => SetFlag(ClassFlags.EnableOnConnect, value); }
    public bool DisableOnConnect { get => Has(ClassFlags.DisableOnConnect); set => SetFlag(ClassFlags.DisableOnConnect, value); }
    public bool IsModule { get => Has(ClassFlags.Module); set => SetFlag(ClassFlags.Module, value); }

    internal void ChildrenChanged() => OnPropertyChanged(nameof(Detail));

    private bool Has(ClassFlags f) => (Folder.Flags & f) == f;

    private void SetFlag(ClassFlags f, bool on)
    {
        var flags = on ? Folder.Flags | f : Folder.Flags & ~f;
        if (SetProperty(Folder.Flags, flags, Folder, (m, v) => m.Flags = v)) Edited();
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

    public bool OnLine { get => Has(TriggerFlags.OnLine); set => SetFlag(TriggerFlags.OnLine, value); }
    public bool OnPrompt { get => Has(TriggerFlags.OnPrompt); set => SetFlag(TriggerFlags.OnPrompt, value); }
    public bool OnInput { get => Has(TriggerFlags.OnInput); set => SetFlag(TriggerFlags.OnInput, value); }
    public bool CaseSensitive { get => Has(TriggerFlags.CaseSensitive); set => SetFlag(TriggerFlags.CaseSensitive, value); }
    public bool MatchColor { get => Has(TriggerFlags.MatchColor); set => SetFlag(TriggerFlags.MatchColor, value); }
    public bool RepeatMatches { get => Has(TriggerFlags.RepeatMatches); set => SetFlag(TriggerFlags.RepeatMatches, value); }
    public bool StopFurther { get => Has(TriggerFlags.StopFurther); set => SetFlag(TriggerFlags.StopFurther, value); }
    public bool Temporary { get => Has(TriggerFlags.Temporary); set => SetFlag(TriggerFlags.Temporary, value); }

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

    private void SetFlag(TriggerFlags f, bool on)
    {
        var flags = on ? _model.Flags | f : _model.Flags & ~f;
        if (SetProperty(_model.Flags, flags, _model, (m, v) => m.Flags = v)) Edited();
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
}

public sealed class ButtonNodeViewModel(Button model, SettingsEditorViewModel owner) : ScriptedNodeViewModel(model, owner)
{
    public override string Label => model.Caption.Length > 0 ? model.Caption : Name.Length > 0 ? Name : "(no caption)";

    public string Caption
    {
        get => model.Caption;
        set { if (SetProperty(model.Caption, value, model, (m, v) => m.Caption = v)) Edited(); }
    }

    public bool IsToggle
    {
        get => model.IsToggle;
        set { if (SetProperty(model.IsToggle, value, model, (m, v) => m.IsToggle = v)) Edited(); }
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
    public override string Label => Name.Length == 0 ? "(no event)" : Name;

    /// <summary>Comma-separated parameter names ($param1,$param2).</summary>
    public string ParametersText
    {
        get => string.Join(", ", model.Parameters);
        set
        {
            var list = (value ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (list.SequenceEqual(model.Parameters)) return;
            model.Parameters.Clear();
            model.Parameters.AddRange(list);
            OnPropertyChanged();
            Edited();
        }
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
