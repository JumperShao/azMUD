using System.Collections.ObjectModel;
using AzMud.Client.Triggers;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.ZScript;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>A recent line from the MUD tested against a trigger's pattern, with what it captured.</summary>
public sealed record RecentLineMatch(string Text, bool IsMatch, string Summary)
{
    public string Mark => IsMatch ? "✓" : "–";

    /// <summary>Makes the line the sample text (clicking it in the list).</summary>
    public System.Windows.Input.ICommand? Use { get; init; }
}

/// <summary>What the Pattern Wizard and the Trigger Tester share: the compiler without a session, and the capture lists.</summary>
public static class PatternTesting
{
    // A script engine without a host compiles patterns as a session does (no variables to embed). One per thread: the
    // pattern cache is not thread-safe, and each headless test runs on its own UI thread.
    private static readonly ThreadLocal<ZScriptEngine> Standalone = new(() => new ZScriptEngine());

    /// <summary>The pattern compiler when the editor has no session (the session's engine otherwise).</summary>
    public static IPatternCompiler StandaloneCompiler() => Standalone.Value!;

    /// <summary>
    /// The captured subpatterns of a test, as cMUD's tester lists them: <c>%1: 120</c>, with the name of a named or
    /// variable capture of the same text (<c>%1 ($coins): 120</c>, <c>%1 (@gold): 120</c>), then the named captures
    /// that have no number. A trigger that repeats within the line lists each further match under its number.
    /// </summary>
    public static IReadOnlyList<string> CaptureLines(TriggerTestResult result)
    {
        var lines = new List<string>();
        for (var i = 0; i < result.Matches.Count; i++)
        {
            var match = result.Matches[i];
            var prefix = result.Matches.Count > 1 ? $"[{i + 1}] " : "";
            if (result.Matches.Count > 1) lines.Add($"{prefix}%0: {match.Args[0]}");
            var numbered = match.Captures.Where(c => c.Kind == TriggerCaptureKind.Numbered).ToList();
            var others = match.Captures.Where(c => c.Kind != TriggerCaptureKind.Numbered).ToList();
            foreach (var c in numbered)
            {
                var alias = others.FirstOrDefault(o => o.Index == c.Index && o.Length == c.Length);
                lines.Add(alias is null ? $"{prefix}%{c.Name}: {c.Value}" : $"{prefix}%{c.Name} ({Label(alias)}): {c.Value}");
            }
            foreach (var o in others.Where(o => !numbered.Any(n => n.Index == o.Index && n.Length == o.Length)))
                lines.Add($"{prefix}{Label(o)}: {o.Value}");
        }
        return lines;
    }

    /// <summary>A short summary of a test for a list of lines: <c>%1=120 %2=coins</c>, or "matches".</summary>
    public static string Summary(TriggerTestResult result)
    {
        if (!result.IsMatch) return "";
        var captures = result.Matches[0].Captures;
        var parts = captures.Where(c => c.Kind == TriggerCaptureKind.Numbered).Select(c => $"%{c.Name}={c.Value}")
            .Concat(captures.Where(c => c.Kind != TriggerCaptureKind.Numbered).Select(c => $"{Label(c)}={c.Value}"))
            .ToList();
        var more = result.Matches.Count > 1 ? $" (×{result.Matches.Count})" : "";
        return (parts.Count == 0 ? "matches" : string.Join("  ", parts)) + more;
    }

    private static string Label(TriggerCapture c) => (c.Kind == TriggerCaptureKind.Variable ? "@" : "$") + c.Name;
}

/// <summary>
/// cMUD's Trigger Tester (help topic "Trigger Tester", the package editor's Test Pattern tab): sample text (typed, or
/// one of the recent lines from the MUD), Test Trigger, whether the trigger's pattern matches and the values of its
/// named patterns and <c>%1..%99</c> subpatterns, and the recent lines the pattern matches. The pattern is compiled and
/// matched by <see cref="TriggerTester"/> with the session's own pattern compiler and the trigger's options, so the
/// captures are the ones the trigger's script would get.
/// </summary>
/// <remarks>Only the trigger's first state (its own pattern) is tested; the lines are plain text, without the ANSI
/// codes an ANSI colour trigger matches at run time.</remarks>
public sealed partial class TriggerTesterViewModel : ViewModelBase
{
    private readonly TriggerNodeViewModel _trigger;
    private readonly Func<IReadOnlyList<string>> _recentLines;
    private readonly Func<IPatternCompiler> _compiler;

    public TriggerTesterViewModel(TriggerNodeViewModel trigger, Func<IReadOnlyList<string>>? recentLines = null,
        Func<IPatternCompiler>? compiler = null)
    {
        _trigger = trigger;
        _recentLines = recentLines ?? (() => []);
        _compiler = compiler ?? PatternTesting.StandaloneCompiler;
        trigger.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(TriggerNodeViewModel.Pattern) or nameof(TriggerNodeViewModel.PatternType)
                or nameof(TriggerNodeViewModel.CaseSensitive) or nameof(TriggerNodeViewModel.Verbatim)
                or nameof(TriggerNodeViewModel.RepeatMatches) or nameof(TriggerNodeViewModel.MatchColor) or "")
            {
                OnPropertyChanged(nameof(Pattern));
                OnPropertyChanged(nameof(PatternKind));
                OnPropertyChanged(nameof(Notes));
                if (HasResult) Test();
            }
        };
    }

    /// <summary>The trigger's pattern (edited on the Pattern row above the tabs).</summary>
    public string Pattern => _trigger.Pattern;

    public string PatternKind => _trigger.Verbatim ? "Verbatim text"
        : _trigger.PatternType == TriggerPatternType.Regex ? "Regular expression" : "zMUD pattern";

    /// <summary>Why the test may differ from the line on the screen.</summary>
    public string Notes
    {
        get
        {
            var notes = new List<string>();
            if (_trigger.MatchColor) notes.Add("ANSI colour triggers match the line's colour codes, which typed text does not have.");
            if (_trigger.Conditions.Count > 0) notes.Add("Only the first state (this pattern) is tested.");
            if (_trigger.TriggerType is TriggerConditionType.Expression or TriggerConditionType.LoopExpression or TriggerConditionType.Manual
                or TriggerConditionType.Alarm or TriggerConditionType.Mxp or TriggerConditionType.Gmcp or TriggerConditionType.Telnet)
                notes.Add($"A {_trigger.TriggerType} trigger does not fire on lines from the MUD; the pattern is tested as text.");
            return string.Join(" ", notes);
        }
    }

    /// <summary>The Sample Text field.</summary>
    [ObservableProperty] public partial string SampleText { get; set; } = "";

    partial void OnSampleTextChanged(string value)
    {
        if (HasResult || value.Length > 0) Test();
    }

    /// <summary>The past lines from the MUD (the drop-down of the Sample Text field).</summary>
    public IReadOnlyList<string> RecentLines => _recentLines();

    [ObservableProperty] public partial string? SelectedRecentLine { get; set; }

    partial void OnSelectedRecentLineChanged(string? value)
    {
        if (value is null) return;
        SampleText = value;
        Test();
    }

    [ObservableProperty] public partial bool HasResult { get; private set; }

    [ObservableProperty] public partial bool IsMatch { get; private set; }

    [ObservableProperty] public partial string MatchStatus { get; private set; } = "Enter a line from the MUD and press Test Trigger.";

    [ObservableProperty] public partial string RegexText { get; private set; } = "";

    [ObservableProperty] public partial string? PatternError { get; private set; }

    /// <summary>The named patterns and <c>%1..%99</c> subpatterns of the sample's match.</summary>
    public ObservableCollection<string> Captures { get; } = [];

    /// <summary>Every recent line, whether it matches and what it captures.</summary>
    public ObservableCollection<RecentLineMatch> RecentResults { get; } = [];

    [ObservableProperty] public partial string RecentMatchStatus { get; private set; } = "";

    /// <summary>Test Trigger: the sample and the recent lines against the trigger's pattern.</summary>
    [RelayCommand]
    public void Test()
    {
        HasResult = true;
        Captures.Clear();
        var compiler = _compiler();
        var flags = _trigger.Flags;
        var result = TriggerTester.Test(compiler, _trigger.Pattern, _trigger.PatternType, flags, SampleText);
        RegexText = result.Regex ?? "";
        PatternError = result.Error;

        RecentResults.Clear();
        var lines = result.Regex is not null && _trigger.Pattern.Length > 0 ? _recentLines() : [];
        foreach (var line in lines)
        {
            var r = TriggerTester.Test(compiler, _trigger.Pattern, _trigger.PatternType, flags, line);
            RecentResults.Add(new RecentLineMatch(line, r.IsMatch, PatternTesting.Summary(r)) { Use = UseRecentLineCommand });
        }
        var matching = RecentResults.Count(r => r.IsMatch);
        RecentMatchStatus = lines.Count == 0 ? "No recent lines from the MUD." : $"{matching} of {lines.Count} recent line{(lines.Count == 1 ? "" : "s")} match";

        if (_trigger.Pattern.Length == 0)
        {
            IsMatch = false;
            MatchStatus = "The trigger has no pattern.";
            return;
        }
        if (result.Regex is null || result.Error is not null)
        {
            IsMatch = false;
            MatchStatus = "Pattern error";
            return;
        }
        IsMatch = result.IsMatch;
        MatchStatus = result.IsMatch ? "The trigger matches the text." : "The trigger does not match the text.";
        foreach (var line in PatternTesting.CaptureLines(result)) Captures.Add(line);
    }

    /// <summary>A recent line clicked: it becomes the sample text.</summary>
    [RelayCommand]
    private void UseRecentLine(RecentLineMatch? line)
    {
        if (line is not null) SampleText = line.Text;
    }
}
