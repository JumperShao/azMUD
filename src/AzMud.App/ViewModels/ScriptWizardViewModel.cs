using System.Collections.ObjectModel;
using System.ComponentModel;
using AzMud.ZScript.Syntax;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>The actions the script wizard offers ("Select an action from this list").</summary>
public enum WizardActionKind
{
    ColorText,
    CaptureLine,
    Command,
    SendText,
    PrintText,
    GagLine,
    SetVariable,
    PlaySound,
    Highlight,
    Substitute,
    RaiseEvent,
    Custom,
}

public sealed record WizardAction(WizardActionKind Kind, string Label, bool TriggerOnly)
{
    public override string ToString() => Label;
}

/// <summary>One step of the script wizard: a small form that generates one line (or block) of zScript.</summary>
public abstract partial class WizardStepViewModel : ViewModelBase
{
    protected WizardStepViewModel(WizardActionKind kind) => Kind = kind;

    public WizardActionKind Kind { get; }

    /// <summary>The step's title in the step list and the overview.</summary>
    public string Title => ScriptWizardViewModel.Actions.First(a => a.Kind == Kind).Label;

    /// <summary>Position in the script (1-based), shown in the step list.</summary>
    [ObservableProperty] public partial int Number { get; internal set; }

    /// <summary>The <c>// comment</c> line before the step (cMUD uses it as the step's description).</summary>
    [ObservableProperty] public partial string Description { get; set; } = "";

    public string ListLabel => $"{Number}. {(Description.Length > 0 ? Description : Title)}";

    public string OverviewLine => $"{Number}. {(Description.Length > 0 ? Description + " — " : "")}{Summary}";

    /// <summary>A sentence describing what the step does.</summary>
    public abstract string Summary { get; }

    /// <summary>The zScript of the step (without the description comment).</summary>
    public abstract string Generate();

    public string Script => (Description.Length > 0 ? "// " + Description + "\n" : "") + Generate();

    /// <summary>Shows the step (its line in the Overview is a link to it).</summary>
    public System.Windows.Input.ICommand? Show { get; internal set; }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(ListLabel) or nameof(OverviewLine) or nameof(Summary)) return;
        base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(ListLabel)));
        base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(OverviewLine)));
        base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(Summary)));
        if (e.PropertyName != nameof(Number)) Changed?.Invoke(this, EventArgs.Empty);
    }

    internal event EventHandler? Changed;

    /// <summary>Wraps text in braces when zScript would otherwise split or expand it differently.</summary>
    protected static string Arg(string text) =>
        text.Length == 0 ? "{}" : text.Any(c => char.IsWhiteSpace(c) || c is ';' or '{' or '}' or '"' or '(' or ')') ? "{" + text + "}" : text;
}

public sealed partial class ColorStep() : WizardStepViewModel(WizardActionKind.ColorText)
{
    public static IReadOnlyList<string> ColorNames { get; } =
        ["red", "green", "yellow", "blue", "magenta", "cyan", "white", "black", "gray", "orange", "purple", "pink", "brown",
         "high,red", "high,green", "high,yellow", "high,blue", "high,magenta", "high,cyan", "high,white"];

    public static IReadOnlyList<string> BackgroundNames { get; } = ["", .. ColorNames.Where(c => !c.StartsWith("high,", StringComparison.Ordinal))];

    [ObservableProperty] public partial string Foreground { get; set; } = "red";
    [ObservableProperty] public partial string Background { get; set; } = "";
    [ObservableProperty] public partial bool Bold { get; set; }
    /// <summary>Colour only the matched words (#CW) instead of the whole line (#COLOR).</summary>
    [ObservableProperty] public partial bool WordsOnly { get; set; }

    public string Attribute => (Bold ? "bold," : "") + Foreground + (Background.Length > 0 ? "," + Background : "");

    public override string Summary => $"Colour the {(WordsOnly ? "matching text" : "line")} {Attribute}";

    public override string Generate() => (WordsOnly ? "#cw " : "#color ") + Arg(Attribute);
}

public sealed partial class CaptureStep() : WizardStepViewModel(WizardActionKind.CaptureLine)
{
    [ObservableProperty] public partial string Window { get; set; } = "log";

    public override string Summary => Window.Length > 0 ? $"Capture the line to the window “{Window}”" : "Capture the line";

    public override string Generate() => Window.Length > 0 ? "#capture " + Arg(Window) : "#capture";
}

public sealed partial class CommandStep() : WizardStepViewModel(WizardActionKind.Command)
{
    [ObservableProperty] public partial string Command { get; set; } = "";

    public override string Summary => $"Run “{Command}”";

    public override string Generate() => Command;
}

public sealed partial class SendStep() : WizardStepViewModel(WizardActionKind.SendText)
{
    [ObservableProperty] public partial string Text { get; set; } = "";

    public override string Summary => $"Send “{Text}” to the MUD";

    public override string Generate() => "#send " + Arg(Text);
}

public sealed partial class PrintStep() : WizardStepViewModel(WizardActionKind.PrintText)
{
    [ObservableProperty] public partial string Text { get; set; } = "";
    /// <summary>Allow triggers to fire on the printed text (#SAY instead of #PRINT).</summary>
    [ObservableProperty] public partial bool TriggersFire { get; set; }

    public override string Summary => $"Show “{Text}” on the screen";

    public override string Generate() => (TriggersFire ? "#say " : "#print ") + Arg(Text);
}

public sealed class GagStep() : WizardStepViewModel(WizardActionKind.GagLine)
{
    public override string Summary => "Remove the line from the screen";

    public override string Generate() => "#gag";
}

public sealed partial class SetVariableStep() : WizardStepViewModel(WizardActionKind.SetVariable)
{
    [ObservableProperty] public partial string Variable { get; set; } = "";
    [ObservableProperty] public partial string Value { get; set; } = "%1";

    public override string Summary => $"Set @{Variable} to {Value}";

    public override string Generate() => "#var " + Variable + " " + Arg(Value);
}

public sealed partial class PlaySoundStep() : WizardStepViewModel(WizardActionKind.PlaySound)
{
    /// <summary>The sound file; empty = a beep.</summary>
    [ObservableProperty] public partial string File { get; set; } = "";

    public override string Summary => File.Length > 0 ? $"Play {File}" : "Beep";

    public override string Generate() => File.Length > 0 ? "#play " + Arg(File) : "#beep";
}

public sealed class HighlightStep() : WizardStepViewModel(WizardActionKind.Highlight)
{
    public override string Summary => "Highlight the line";

    public override string Generate() => "#highlight";
}

public sealed partial class SubstituteStep() : WizardStepViewModel(WizardActionKind.Substitute)
{
    [ObservableProperty] public partial string Text { get; set; } = "";

    public override string Summary => $"Replace the matching text with “{Text}”";

    public override string Generate() => "#sub " + Arg(Text);
}

public sealed partial class RaiseEventStep() : WizardStepViewModel(WizardActionKind.RaiseEvent)
{
    [ObservableProperty] public partial string EventName { get; set; } = "";
    [ObservableProperty] public partial string Arguments { get; set; } = "";

    public override string Summary => $"Raise the event {EventName}{(Arguments.Length > 0 ? " with " + Arguments : "")}";

    public override string Generate() => "#raise " + Arg(EventName) + (Arguments.Length > 0 ? " " + Arguments : "");
}

public sealed partial class CustomStep() : WizardStepViewModel(WizardActionKind.Custom)
{
    [ObservableProperty] public partial string Code { get; set; } = "";

    public override string Summary
    {
        get
        {
            var first = Code.Split('\n')[0].Trim();
            return first.Length == 0 ? "Custom script" : "Custom script: " + (first.Length > 50 ? first[..50] + "…" : first);
        }
    }

    public override string Generate() => Code;
}

/// <summary>
/// cMUD's Script Wizard (help topic "Script Wizard"): the script as a list of steps, each with a small form
/// (colour text, capture the line to a window, run an alias or command, gag, set a variable, play a sound, highlight,
/// substitute, raise an event, custom script), with Add new step, Convert step, Delete and reorder, and the generated
/// script ("Current script summary"). The generated zScript is written to the setting's script (the Script Text tab); the
/// script is parsed back into steps with AzMud.ZScript's parser, and anything the wizard does not recognise becomes a
/// Custom script step ("edited by hand").
/// </summary>
public sealed partial class ScriptWizardViewModel : ViewModelBase
{
    private readonly ScriptedNodeViewModel _node;
    private readonly Func<bool> _getHide;
    private readonly Action<bool> _setHide;
    private string? _lastGenerated;
    private bool _loading;

    public ScriptWizardViewModel(ScriptedNodeViewModel node, Func<bool>? getHide = null, Action<bool>? setHide = null)
    {
        _node = node;
        _getHide = getHide ?? (() => false);
        _setHide = setHide ?? (_ => { });
        IsTrigger = node is TriggerNodeViewModel;
        AvailableActions = Actions.Where(a => IsTrigger || !a.TriggerOnly).ToList();
        SelectedAction = AvailableActions[0];
        Steps.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasSteps));
        Load();
    }

    public static IReadOnlyList<WizardAction> Actions { get; } =
    [
        new(WizardActionKind.ColorText, "Colour text from the MUD", true),
        new(WizardActionKind.CaptureLine, "Capture the matched line to another window", true),
        new(WizardActionKind.Command, "Execute an alias or send a command", false),
        new(WizardActionKind.SendText, "Send text to the MUD", false),
        new(WizardActionKind.PrintText, "Print text to the screen", false),
        new(WizardActionKind.GagLine, "Gag (remove) the matching line", true),
        new(WizardActionKind.SetVariable, "Set a variable to a captured value", false),
        new(WizardActionKind.PlaySound, "Play a sound", false),
        new(WizardActionKind.Highlight, "Highlight the matching line", true),
        new(WizardActionKind.Substitute, "Substitute the matching text", true),
        new(WizardActionKind.RaiseEvent, "Raise an event", false),
        new(WizardActionKind.Custom, "Custom script", false),
    ];

    public bool IsTrigger { get; }

    public IReadOnlyList<WizardAction> AvailableActions { get; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConvertStepCommand))]
    public partial WizardAction? SelectedAction { get; set; }

    public ObservableCollection<WizardStepViewModel> Steps { get; } = [];

    public bool HasSteps => Steps.Count > 0;

    /// <summary>The selected step (null: the Overview).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOverview))]
    [NotifyCanExecuteChangedFor(nameof(DeleteStepCommand), nameof(MoveStepUpCommand), nameof(MoveStepDownCommand), nameof(ConvertStepCommand))]
    public partial WizardStepViewModel? SelectedStep { get; set; }

    public bool IsOverview => SelectedStep is null;

    /// <summary>The script as the wizard generates it ("Current script summary").</summary>
    [ObservableProperty] public partial string ScriptSummary { get; private set; } = "";

    /// <summary>Parts of the script were not written by the wizard; they are Custom script steps.</summary>
    [ObservableProperty] public partial bool EditedByHand { get; private set; }

    /// <summary>"Hide wizard by default": the Script Text tab is shown first (a preference).</summary>
    public bool HideByDefault
    {
        get => _getHide();
        set
        {
            if (_getHide() == value) return;
            _setHide(value);
            OnPropertyChanged();
        }
    }

    [RelayCommand]
    private void ShowOverview() => SelectedStep = null;

    /// <summary>A step's line in the Overview clicked: that step.</summary>
    [RelayCommand]
    private void ShowStep(WizardStepViewModel? step)
    {
        if (step is not null && Steps.Contains(step)) SelectedStep = step;
    }

    private bool CanConvertStep() =>
        SelectedStep is { } step && SelectedAction is { } action && CanConvert(step, action.Kind);

    /// <summary>
    /// Convert step: the selected step becomes the action chosen in the list, when they are compatible (cMUD: any step can
    /// become a Custom script step; here also a text step (command, send, print, substitute) another text step, and a
    /// Custom script step the step its code is).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanConvertStep))]
    public void ConvertStep()
    {
        if (SelectedStep is not { } step || SelectedAction is not { } action || Convert(step, action.Kind) is not { } converted) return;
        converted.Description = step.Description;
        Attach(converted);
        Steps[Steps.IndexOf(step)] = converted;
        Renumber();
        SelectedStep = converted;
        Write();
    }

    /// <summary>Whether <paramref name="step"/> can be converted to a <paramref name="to"/> step.</summary>
    public static bool CanConvert(WizardStepViewModel step, WizardActionKind to) => Convert(step, to) is not null;

    /// <summary>The <paramref name="to"/> step that does what <paramref name="step"/> does, or null when they are not compatible.</summary>
    public static WizardStepViewModel? Convert(WizardStepViewModel step, WizardActionKind to)
    {
        if (step.Kind == to) return null;
        if (to == WizardActionKind.Custom) return new CustomStep { Code = step.Generate() };
        if (step is CustomStep custom)
            return Recognize(custom.Code.Trim()) is { } recognized && recognized.Kind == to ? recognized : null;
        if (TextOf(step) is not { } text) return null;
        return to switch
        {
            WizardActionKind.Command => new CommandStep { Command = text },
            WizardActionKind.SendText => new SendStep { Text = text },
            WizardActionKind.PrintText => new PrintStep { Text = text },
            WizardActionKind.Substitute => new SubstituteStep { Text = text },
            _ => null,
        };
    }

    private static string? TextOf(WizardStepViewModel step) => step switch
    {
        CommandStep c => c.Command,
        SendStep s => s.Text,
        PrintStep p => p.Text,
        SubstituteStep s => s.Text,
        _ => null,
    };

    [RelayCommand]
    public void AddStep()
    {
        if (SelectedAction is not { } action) return;
        var step = Create(action.Kind);
        Attach(step);
        var index = SelectedStep is { } s ? Steps.IndexOf(s) + 1 : Steps.Count;
        Steps.Insert(index, step);
        Renumber();
        SelectedStep = step;
        Write();
    }

    private bool HasStep() => SelectedStep is not null;

    [RelayCommand(CanExecute = nameof(HasStep))]
    private void DeleteStep()
    {
        if (SelectedStep is not { } step) return;
        var index = Steps.IndexOf(step);
        Steps.Remove(step);
        Renumber();
        SelectedStep = Steps.Count == 0 ? null : Steps[Math.Min(index, Steps.Count - 1)];
        Write();
    }

    private bool CanMoveStepUp() => SelectedStep is { } s && Steps.IndexOf(s) > 0;
    private bool CanMoveStepDown() => SelectedStep is { } s && Steps.IndexOf(s) < Steps.Count - 1;

    [RelayCommand(CanExecute = nameof(CanMoveStepUp))]
    private void MoveStepUp() => MoveStep(-1);

    [RelayCommand(CanExecute = nameof(CanMoveStepDown))]
    private void MoveStepDown() => MoveStep(+1);

    private void MoveStep(int delta)
    {
        if (SelectedStep is not { } step) return;
        var index = Steps.IndexOf(step);
        var target = index + delta;
        if (target < 0 || target >= Steps.Count) return;
        Steps.Move(index, target);
        Renumber();
        SelectedStep = step;
        MoveStepUpCommand.NotifyCanExecuteChanged();
        MoveStepDownCommand.NotifyCanExecuteChanged();
        Write();
    }

    /// <summary>Re-reads the setting's script into steps (when the wizard is shown after the script was edited as text).</summary>
    public void Load()
    {
        var script = _node.Script;
        if (script == _lastGenerated) return;
        _loading = true;
        try
        {
            var selected = SelectedStep is { } s ? Steps.IndexOf(s) : -1;
            Steps.Clear();
            var steps = Parse(script, out var byHand);
            foreach (var step in steps)
            {
                Attach(step);
                Steps.Add(step);
            }
            Renumber();
            EditedByHand = byHand;
            SelectedStep = selected >= 0 && selected < Steps.Count ? Steps[selected] : null;
            ScriptSummary = Generate();
            _lastGenerated = script == ScriptSummary ? script : null;
        }
        finally { _loading = false; }
    }

    /// <summary>The script of all the steps.</summary>
    public string Generate() => string.Join("\n", Steps.Select(s => s.Script));

    private void Attach(WizardStepViewModel step)
    {
        step.Show = ShowStepCommand;
        step.Changed += (_, _) =>
        {
            if (_loading) return;
            Write();
            if (ReferenceEquals(step, SelectedStep)) ConvertStepCommand.NotifyCanExecuteChanged();
        };
    }

    private void Renumber()
    {
        for (var i = 0; i < Steps.Count; i++) Steps[i].Number = i + 1;
    }

    private void Write()
    {
        var script = Generate();
        ScriptSummary = script;
        _lastGenerated = script;
        _node.Script = script;
    }

    public static WizardStepViewModel Create(WizardActionKind kind) => kind switch
    {
        WizardActionKind.ColorText => new ColorStep(),
        WizardActionKind.CaptureLine => new CaptureStep(),
        WizardActionKind.Command => new CommandStep(),
        WizardActionKind.SendText => new SendStep(),
        WizardActionKind.PrintText => new PrintStep(),
        WizardActionKind.GagLine => new GagStep(),
        WizardActionKind.SetVariable => new SetVariableStep(),
        WizardActionKind.PlaySound => new PlaySoundStep(),
        WizardActionKind.Highlight => new HighlightStep(),
        WizardActionKind.Substitute => new SubstituteStep(),
        WizardActionKind.RaiseEvent => new RaiseEventStep(),
        _ => new CustomStep(),
    };

    // ------------------------------------------------------------------ parsing

    /// <summary>
    /// Splits a script into steps, as cMUD does: line by line, only lines that are not indented start a step (so a
    /// block stays in one step), and a <c>// comment</c> line starts a step and describes it. Each part is parsed with
    /// the zScript parser: the commands the wizard writes become their steps, anything else a Custom script step.
    /// </summary>
    public static List<WizardStepViewModel> Parse(string script, out bool editedByHand)
    {
        editedByHand = false;
        var steps = new List<WizardStepViewModel>();
        if (string.IsNullOrWhiteSpace(script)) return steps;
        string? description = null;
        foreach (var unit in Units(script))
        {
            var trimmed = unit.Trim();
            if (trimmed.StartsWith("//", StringComparison.Ordinal) && !trimmed.Contains('\n'))
            {
                if (description is not null)
                {
                    steps.Add(new CustomStep { Description = description });
                    editedByHand = true;
                }
                description = trimmed[2..].Trim();
                continue;
            }
            var step = Recognize(unit);
            if (step is null)
            {
                step = new CustomStep { Code = unit };
                editedByHand = true;
            }
            if (description is not null) step.Description = description;
            description = null;
            steps.Add(step);
        }
        if (description is not null)
        {
            steps.Add(new CustomStep { Description = description });
            editedByHand = true;
        }
        return steps;
    }

    /// <summary>The parts of the script: each starts at a line that is not indented and not inside braces.</summary>
    private static List<string> Units(string script)
    {
        var units = new List<string>();
        var current = new List<string>();
        var depth = 0;
        foreach (var raw in script.ReplaceLineEndings("\n").Split('\n'))
        {
            var startsUnit = depth <= 0 && raw.Length > 0 && !char.IsWhiteSpace(raw[0]) && raw[0] != '}';
            if (startsUnit && current.Count > 0)
            {
                units.Add(string.Join("\n", current));
                current.Clear();
            }
            if (raw.Trim().Length == 0 && current.Count == 0) continue;
            current.Add(raw);
            foreach (var c in raw)
                if (c == '{') depth++;
                else if (c == '}') depth--;
        }
        if (current.Count > 0) units.Add(string.Join("\n", current).TrimEnd());
        return units;
    }

    private static WizardStepViewModel? Recognize(string unit)
    {
        if (unit.Contains('\n')) return null;
        var parsed = ScriptParser.Parse(unit);
        if (parsed.HasErrors || parsed.Root.Statements.Count != 1) return null;
        switch (parsed.Root.Statements[0])
        {
            case CommandStatement c:
            {
                var args = c.Args;
                string A(int i) => i < args.Count ? args[i].Content : "";
                switch (c.Command.Name)
                {
                    case "COLOR" or "CW" when args.Count == 1:
                        return ColorFrom(A(0), c.Command.Name == "CW");
                    case "CAPTURE" when args.Count <= 1:
                        return new CaptureStep { Window = A(0) };
                    case "GAG" when args.Count == 0:
                        return new GagStep();
                    case "HIGHLIGHT" when args.Count == 0:
                        return new HighlightStep();
                    case "BEEP" when args.Count == 0:
                        return new PlaySoundStep();
                    case "PLAY" when args.Count == 1:
                        return new PlaySoundStep { File = A(0) };
                    case "SEND" when args.Count == 1:
                        return new SendStep { Text = A(0) };
                    case "PRINT" when args.Count == 1:
                        return new PrintStep { Text = A(0) };
                    case "SAY" when args.Count == 1:
                        return new PrintStep { Text = A(0), TriggersFire = true };
                    case "SUBSTITUTE" when args.Count == 1:
                        return new SubstituteStep { Text = A(0) };
                    case "VARIABLE" when args.Count == 2:
                        return new SetVariableStep { Variable = A(0), Value = A(1) };
                    case "RAISEEVENT" when args.Count >= 1:
                        return new RaiseEventStep { EventName = A(0), Arguments = string.Join(" ", args.Skip(1).Select(a => a.Raw)) };
                }
                return null;
            }
            case TextStatement t when t.FirstWord is not null && !unit.TrimStart().StartsWith('#'):
                return new CommandStep { Command = unit.Trim() };
            default:
                return null;
        }
    }

    private static ColorStep? ColorFrom(string attribute, bool words)
    {
        var parts = attribute.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
        var bold = parts.Remove("bold");
        var high = parts.Remove("high");
        if (parts.Count is 0 or > 2) return null;
        var fg = (high ? "high," : "") + parts[0];
        var step = new ColorStep { Foreground = fg, Background = parts.Count > 1 ? parts[1] : "", Bold = bold, WordsOnly = words };
        return step.Attribute.Equals(attribute.Replace(" ", "", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase) ? step : null;
    }
}
