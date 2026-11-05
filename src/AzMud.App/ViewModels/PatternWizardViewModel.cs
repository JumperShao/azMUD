using System.Collections.ObjectModel;
using System.Text;
using AzMud.Client.Triggers;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>What a highlighted part of the sample text is replaced with in the pattern.</summary>
public enum PatternMatchKind { Literal, Digits, Number, Word, Alphanumeric, Spaces, Punctuation, NonSpace, AnyText, List }

/// <summary>An entry of the wizard's "select the type of match" list.</summary>
public sealed record PatternMatchChoice(PatternMatchKind Kind, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// A part of the pattern shown under the sample text: literal text, or a wildcard with the text it stands for (at
/// <see cref="SampleStart"/> in the sample line), in the colour of its highlight.
/// </summary>
public sealed record PatternPartViewModel(string Text, string? Sample, bool IsWildcard, int ColorIndex, int SampleStart = 0, int SampleLength = 0)
{
    public string Tip => IsWildcard ? $"{Text} matches “{Sample}”: click to change it" : "literal text";

    /// <summary>Highlights the part again (the wizard's <see cref="PatternWizardViewModel.SelectPartCommand"/>).</summary>
    public System.Windows.Input.ICommand? Select { get; init; }
}

/// <summary>
/// cMUD's trigger Pattern Wizard (help topic "Pattern Wizard"): a sample line from the MUD, parts of it highlighted and
/// replaced with wildcards (<c>%d</c>, <c>%w</c>, <c>%s</c>, <c>*</c>, <c>{a|b}</c>...), optional captures (<c>(...)</c>,
/// named <c>($name:...)</c> or <c>&amp;...{var}</c>), start/end anchors, Merge (the selection, or another sample line:
/// the least greedy wildcards that match both), Undo/Redo, and a live tester (<see cref="TriggerTester"/>: the session's
/// own pattern compiler, as the trigger processor uses it) on the sample and on the recent lines from the MUD.
/// </summary>
/// <remarks>
/// As in cMUD, the Match list, Save captured subpattern and Name apply to the highlighted text at once when the wizard
/// made the pattern (all the changes to one highlight are one Undo step); clicking a coloured part highlights it again
/// to change it. A pattern typed by hand changes only on Merge.
/// </remarks>
public sealed partial class PatternWizardViewModel : ViewModelBase
{
    private sealed class Segment
    {
        public int Start;
        public int Length;
        public PatternMatchKind Kind;
        public bool Capture;
        public string? Name;
        public bool AsVariable;
        public string? ListItems;
        public List<string> Samples = [];
        public int End => Start + Length;
        public Segment Copy() => new()
        {
            Start = Start, Length = Length, Kind = Kind, Capture = Capture, Name = Name, AsVariable = AsVariable,
            ListItems = ListItems, Samples = [.. Samples],
        };
    }

    private sealed record Snapshot(string Pattern, string? Base, List<Segment> Segments, bool AnchorStart, bool AnchorEnd);

    private readonly TriggerNodeViewModel _trigger;
    private readonly Func<IReadOnlyList<string>> _recentLines;
    private readonly Func<IPatternCompiler> _compiler;
    private readonly Stack<Snapshot> _undo = new();
    private readonly Stack<Snapshot> _redo = new();
    private List<Segment> _segments = [];
    private string? _base;
    private string? _lastBuilt;
    private bool _building;

    public PatternWizardViewModel(TriggerNodeViewModel trigger, Func<IReadOnlyList<string>>? recentLines = null,
        Func<IPatternCompiler>? compiler = null)
    {
        _trigger = trigger;
        _recentLines = recentLines ?? (() => []);
        _compiler = compiler ?? PatternTesting.StandaloneCompiler;
        SelectedChoice = Choices[1];
        ReadAnchors();
        trigger.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(TriggerNodeViewModel.Pattern) or nameof(TriggerNodeViewModel.PatternType)
                or nameof(TriggerNodeViewModel.CaseSensitive) or nameof(TriggerNodeViewModel.Verbatim)
                or nameof(TriggerNodeViewModel.RepeatMatches) or "")
            {
                OnPropertyChanged(nameof(Pattern));
                OnPropertyChanged(nameof(IsRegex));
                OnPropertyChanged(nameof(CanBuild));
                OnPropertyChanged(nameof(HelpText));
                if (!_building) ReadAnchors();
                Test();
            }
        };
        Test();
    }

    public static IReadOnlyList<PatternMatchChoice> Choices { get; } =
    [
        new(PatternMatchKind.Literal, "Match exactly this text"),
        new(PatternMatchKind.Digits, "Match any digits (%d)"),
        new(PatternMatchKind.Number, "Match a number, with a sign (%n)"),
        new(PatternMatchKind.Word, "Match any word (%w)"),
        new(PatternMatchKind.Alphanumeric, "Match letters and digits (%a)"),
        new(PatternMatchKind.Spaces, "Match any spaces (%s)"),
        new(PatternMatchKind.Punctuation, "Match any punctuation (%p)"),
        new(PatternMatchKind.NonSpace, "Match any text without spaces (%x)"),
        new(PatternMatchKind.AnyText, "Match any text (*)"),
        new(PatternMatchKind.List, "Match one of a list ({a|b})"),
    ];

    /// <summary>The trigger's pattern (the wizard's Pattern field; typing in it edits the trigger).</summary>
    public string Pattern
    {
        get => _trigger.Pattern;
        set => _trigger.Pattern = value ?? "";
    }

    public bool IsRegex => _trigger.PatternType == TriggerPatternType.Regex;

    /// <summary>Wildcards and Merge are for zMUD patterns; regex triggers get the tester and tips only.</summary>
    public bool CanBuild => !IsRegex;

    public string HelpText => IsRegex
        ? "Regular expression tips: \\d+ digits, \\w+ a word, .* any text, (…) captures %1, (?<name>…) captures $name, ^ and $ anchor the line. Wildcards and Merge are not available for regular expressions; the tester still works."
        : _trigger.TriggerType == TriggerConditionType.Alarm
            ? "Alarm patterns: *5 = every 5 seconds, 30 = at :30 of every minute, 10:30 = minute 10 second 30 of every hour, +5 = once after 5 seconds."
            : "Type or pick a line from the MUD and press Enter. Then highlight a part that changes and choose what it should match; click a coloured part to change it. Merge without a highlight merges another sample line into the pattern.";

    /// <summary>The sample line from the MUD (the Text field).</summary>
    [ObservableProperty] public partial string SampleText { get; set; } = "";

    partial void OnSampleTextChanged(string value)
    {
        _selLength = 0;
        _session = false;
        SelectedText = "";
        Test();
    }

    /// <summary>The selection in the sample text; the last non-empty selection is kept when the text box loses focus.</summary>
    [ObservableProperty] public partial int SelectionStart { get; set; }

    [ObservableProperty] public partial int SelectionEnd { get; set; }

    /// <summary>The highlighted text Merge applies the choice to.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedTextDisplay))]
    public partial string SelectedText { get; private set; } = "";

    public string SelectedTextDisplay => SelectedText.Length > 0 ? $"“{SelectedText}”" : "(none yet: highlight the part that changes)";

    private int _selStart, _selLength;

    /// <summary>The highlight has been applied to the pattern: later changes to the controls edit it (one Undo step).</summary>
    private bool _session;

    /// <summary>The controls are being set from a part of the pattern (not a change to apply).</summary>
    private bool _loadingControls;

    partial void OnSelectionStartChanged(int value) => CaptureSelection();

    partial void OnSelectionEndChanged(int value) => CaptureSelection();

    private void CaptureSelection()
    {
        var start = Math.Min(SelectionStart, SelectionEnd);
        var end = Math.Max(SelectionStart, SelectionEnd);
        start = Math.Clamp(start, 0, SampleText.Length);
        end = Math.Clamp(end, 0, SampleText.Length);
        if (end <= start) return; // a caret (or the focus leaving the box) keeps the last highlight
        if (_selLength > 0 && start == _selStart && end - start == _selLength) return;
        _selStart = start;
        _selLength = end - start;
        _session = false;
        SelectedText = SampleText.Substring(start, end - start);
        LoadControls();
    }

    /// <summary>
    /// A highlight that is a wildcard of the pattern shows its match type and capture (so they can be changed); any
    /// other highlight starts without a capture, keeping the match type chosen last.
    /// </summary>
    private void LoadControls()
    {
        _loadingControls = true;
        try
        {
            var segment = IsBuilt && SampleText == _base ? _segments.FirstOrDefault(s => s.Start == _selStart && s.Length == _selLength) : null;
            if (segment is not null)
            {
                SelectedChoice = Choices.First(c => c.Kind == segment.Kind);
                SaveCapture = segment.Capture && segment.Name is null;
                CaptureName = segment.Name ?? "";
                CaptureIntoVariable = segment.AsVariable;
                ListItems = segment.ListItems ?? "";
            }
            else
            {
                SaveCapture = false;
                CaptureName = "";
                CaptureIntoVariable = false;
                ListItems = SelectedChoice?.Kind == PatternMatchKind.List ? SelectedText : "";
            }
        }
        finally { _loadingControls = false; }
    }

    /// <summary>Highlights a part of the sample text (as the mouse would).</summary>
    public void Select(int start, int length)
    {
        SelectionStart = start;
        SelectionEnd = start + length;
        CaptureSelection();
    }

    /// <summary>Clicking a coloured part: its text in the sample is highlighted again, with its match type and capture.</summary>
    [RelayCommand]
    public void SelectPart(PatternPartViewModel? part)
    {
        if (part is not { IsWildcard: true } || part.SampleStart + part.SampleLength > SampleText.Length) return;
        Select(part.SampleStart, part.SampleLength);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsListChoice))]
    public partial PatternMatchChoice? SelectedChoice { get; set; }

    public bool IsListChoice => SelectedChoice?.Kind == PatternMatchKind.List;

    partial void OnSelectedChoiceChanged(PatternMatchChoice? value)
    {
        if (_loadingControls) return;
        if (value?.Kind == PatternMatchKind.List && ListItems.Length == 0)
        {
            _loadingControls = true;
            try { ListItems = SelectedText; }
            finally { _loadingControls = false; }
        }
        ApplyLive();
    }

    /// <summary>The items of a list match, '|'-separated (the highlighted text by default).</summary>
    [ObservableProperty] public partial string ListItems { get; set; } = "";

    partial void OnListItemsChanged(string value)
    {
        if (!_loadingControls && IsListChoice) ApplyLive();
    }

    /// <summary>"Save captured subpattern": the match is captured (%1...).</summary>
    [ObservableProperty] public partial bool SaveCapture { get; set; }

    partial void OnSaveCaptureChanged(bool value)
    {
        if (!_loadingControls) ApplyLive();
    }

    /// <summary>Optional capture name: <c>($name:%d)</c>, or <c>&amp;%d{name}</c> with <see cref="CaptureIntoVariable"/>.</summary>
    [ObservableProperty] public partial string CaptureName { get; set; } = "";

    partial void OnCaptureNameChanged(string value)
    {
        if (!_loadingControls) ApplyLive();
    }

    /// <summary>Capture straight into the variable @name (<c>&amp;%d{name}</c>) instead of the local $name.</summary>
    [ObservableProperty] public partial bool CaptureIntoVariable { get; set; }

    partial void OnCaptureIntoVariableChanged(bool value)
    {
        if (!_loadingControls && CaptureName.Trim().Length > 0) ApplyLive();
    }

    [ObservableProperty] public partial bool AnchorStart { get; set; }

    [ObservableProperty] public partial bool AnchorEnd { get; set; }

    partial void OnAnchorStartChanged(bool value) => ApplyAnchor();

    partial void OnAnchorEndChanged(bool value) => ApplyAnchor();

    private bool _readingAnchors;

    private void ReadAnchors()
    {
        _readingAnchors = true;
        try
        {
            var p = _trigger.Pattern;
            AnchorStart = p.StartsWith('^');
            AnchorEnd = p.EndsWith('$') && !p.EndsWith("~$", StringComparison.Ordinal);
        }
        finally { _readingAnchors = false; }
    }

    private void ApplyAnchor()
    {
        if (_readingAnchors || IsRegex) return;
        _session = false;
        Remember();
        if (IsBuilt) Rebuild();
        else
        {
            var p = _trigger.Pattern;
            if (p.StartsWith('^')) p = p[1..];
            if (p.EndsWith('$') && !p.EndsWith("~$", StringComparison.Ordinal)) p = p[..^1];
            SetPattern((AnchorStart ? "^" : "") + p + (AnchorEnd ? "$" : ""));
        }
    }

    [ObservableProperty] public partial bool IsMatch { get; private set; }

    [ObservableProperty] public partial string MatchStatus { get; private set; } = "";

    [ObservableProperty] public partial string RegexPreview { get; private set; } = "";

    [ObservableProperty] public partial string? PatternError { get; private set; }

    public ObservableCollection<string> Captures { get; } = [];

    /// <summary>The recent lines from the MUD the pattern matches, with their captures (the tester on the recent lines).</summary>
    public ObservableCollection<RecentLineMatch> RecentMatches { get; } = [];

    /// <summary>"3 of 25 recent lines match".</summary>
    [ObservableProperty] public partial string RecentMatchStatus { get; private set; } = "";

    public ObservableCollection<PatternPartViewModel> Parts { get; } = [];

    /// <summary>Recent lines from the MUD for the Text drop-down.</summary>
    public IReadOnlyList<string> RecentLines => _recentLines();

    [ObservableProperty] public partial string? SelectedRecentLine { get; set; }

    partial void OnSelectedRecentLineChanged(string? value)
    {
        if (value is null) return;
        SampleText = value;
        UseText();
    }

    /// <summary>"Next: Add Actions": show the script wizard.</summary>
    public event EventHandler? NextRequested;

    /// <summary>Copies text to the clipboard (set by the view).</summary>
    public Action<string>? CopyToClipboard { get; set; }

    private bool IsBuilt => _base is not null && _lastBuilt == _trigger.Pattern;

    // ------------------------------------------------------------------ commands

    /// <summary>Enter / ↑: the sample text becomes the pattern (no wildcards yet).</summary>
    [RelayCommand]
    public void UseText()
    {
        if (IsRegex) return;
        _session = false;
        Remember();
        _base = SampleText;
        _segments = [];
        Rebuild();
    }

    /// <summary>↓: the pattern's sample text back into the Text field (wildcards replaced by what they matched).</summary>
    [RelayCommand]
    private void SampleFromPattern()
    {
        if (_base is not null) SampleText = _base;
    }

    /// <summary>
    /// Merge: with a highlight, replaces it with the chosen match (and capture); without one, merges the sample line into
    /// the pattern, choosing the least greedy wildcard for every part that differs.
    /// </summary>
    [RelayCommand]
    public void Merge()
    {
        if (IsRegex) return;
        if (_selLength > 0 && _selStart + _selLength <= SampleText.Length)
        {
            MergeSelection();
            return;
        }
        if (_base is null || !IsBuilt)
        {
            UseText();
            return;
        }
        if (SampleText != _base) MergeLine(SampleText);
    }

    /// <summary>
    /// A change to the Match list or the capture controls with text highlighted: applied at once when the wizard owns
    /// the pattern (it made it from this sample, or the pattern is empty); a hand-typed pattern waits for Merge.
    /// </summary>
    private void ApplyLive()
    {
        if (IsRegex || _selLength == 0 || _selStart + _selLength > SampleText.Length) return;
        var owned = IsBuilt && SampleText == _base;
        if (!owned && _trigger.Pattern.Length > 0) return;
        if (!_session) Remember();
        _session = true;
        if (!owned)
        {
            _base = SampleText;
            _segments = [];
        }
        ApplySegment();
    }

    /// <summary>Replaces the highlighted part of the sample with the chosen match (a plain Literal removes the wildcard).</summary>
    private void ApplySegment()
    {
        var segment = NewSegment(_selStart, _selLength);
        if (_segments.FirstOrDefault(s => s.Start == segment.Start && s.Length == segment.Length) is { } same)
            segment.Samples = [.. same.Samples]; // keep the merged lines it stands for
        _segments.RemoveAll(s => s.Start < segment.End && segment.Start < s.End);
        if (segment.Kind != PatternMatchKind.Literal || segment.Capture) _segments.Add(segment);
        _segments.Sort((a, b) => a.Start.CompareTo(b.Start));
        Rebuild();
    }

    private void MergeSelection()
    {
        var start = _selStart;
        var length = _selLength;
        if (_session && IsBuilt && SampleText == _base)
        {
            ApplySegment(); // already applied as it was chosen
            ClearSelection();
            return;
        }
        Remember();
        if (!IsBuilt || SampleText != _base)
        {
            // A pattern typed by hand that contains the highlighted text: replace it there.
            var escaped = Escape(SampleText.Substring(start, length));
            var at = IsBuilt ? -1 : _trigger.Pattern.IndexOf(escaped, StringComparison.Ordinal);
            if (at >= 0 && _trigger.Pattern != Escape(SampleText))
            {
                SetPattern(_trigger.Pattern[..at] + Token(NewSegment(start, length)) + _trigger.Pattern[(at + escaped.Length)..]);
                ClearSelection();
                return;
            }
            // Otherwise start from the sample text.
            _base = SampleText;
            _segments = [];
        }
        ApplySegment();
        ClearSelection();
    }

    private Segment NewSegment(int start, int length)
    {
        var sample = SampleText.Substring(start, length);
        var kind = SelectedChoice?.Kind ?? PatternMatchKind.AnyText;
        return new Segment
        {
            Start = start,
            Length = length,
            Kind = kind,
            Capture = SaveCapture || CaptureName.Trim().Length > 0,
            Name = CaptureName.Trim().TrimStart('$', '@', '&') is { Length: > 0 } n ? n : null,
            AsVariable = CaptureIntoVariable,
            ListItems = kind == PatternMatchKind.List ? (ListItems.Length > 0 ? ListItems : sample) : null,
            Samples = [sample],
        };
    }

    private void ClearSelection()
    {
        _selLength = 0;
        _session = false;
        _loadingControls = true;
        try
        {
            SelectedText = "";
            CaptureName = "";
            SaveCapture = false;
            CaptureIntoVariable = false;
            ListItems = "";
        }
        finally { _loadingControls = false; }
    }

    private void MergeLine(string line)
    {
        Remember();
        var baseTokens = Tokenize(_base!);
        var lineTokens = Tokenize(line);
        // Longest common subsequence of the tokens (lines are short).
        var n = baseTokens.Count;
        var m = lineTokens.Count;
        var lcs = new int[n + 1, m + 1];
        for (var i = n - 1; i >= 0; i--)
            for (var j = m - 1; j >= 0; j--)
                lcs[i, j] = baseTokens[i].Text == lineTokens[j].Text ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
        int bi = 0, li = 0;
        var runs = new List<(int BaseStart, int BaseEnd, string Other)>();
        while (bi < n || li < m)
        {
            if (bi < n && li < m && baseTokens[bi].Text == lineTokens[li].Text)
            {
                bi++;
                li++;
                continue;
            }
            int b0 = bi, l0 = li;
            while ((bi < n || li < m) && !(bi < n && li < m && baseTokens[bi].Text == lineTokens[li].Text))
            {
                if (li >= m || (bi < n && lcs[bi + 1, li] >= lcs[bi, li + 1])) bi++;
                else li++;
            }
            var bStart = b0 < n ? baseTokens[b0].Start : _base!.Length;
            var bEnd = bi > b0 ? baseTokens[bi - 1].Start + baseTokens[bi - 1].Text.Length : bStart;
            var other = li > l0 ? line[lineTokens[l0].Start..(lineTokens[li - 1].Start + lineTokens[li - 1].Text.Length)] : "";
            if (bEnd == bStart)
            {
                // Text only in the new line: widen to the previous token of the pattern.
                if (b0 > 0)
                {
                    bStart = baseTokens[b0 - 1].Start;
                    other = baseTokens[b0 - 1].Text + other;
                }
                else continue;
            }
            runs.Add((bStart, bEnd, other));
        }

        foreach (var (start, end, other) in runs)
        {
            var overlapping = _segments.Where(s => s.Start < end && start < s.End).ToList();
            var s0 = Math.Min(start, overlapping.Count > 0 ? overlapping.Min(s => s.Start) : start);
            var s1 = Math.Max(end, overlapping.Count > 0 ? overlapping.Max(s => s.End) : end);
            var samples = new List<string> { _base![s0..s1], other };
            foreach (var o in overlapping) samples.AddRange(o.Samples);
            var merged = new Segment
            {
                Start = s0,
                Length = s1 - s0,
                Kind = LeastGreedy(samples),
                Capture = overlapping.Any(o => o.Capture),
                Name = overlapping.Select(o => o.Name).FirstOrDefault(x => x is not null),
                AsVariable = overlapping.Any(o => o.AsVariable),
                Samples = samples,
            };
            _segments.RemoveAll(overlapping.Contains);
            _segments.Add(merged);
        }
        _segments.Sort((a, b) => a.Start.CompareTo(b.Start));
        Rebuild();
    }

    private static PatternMatchKind LeastGreedy(IEnumerable<string> samples)
    {
        var all = samples.Where(s => s.Length > 0).ToList();
        if (all.Count == 0) return PatternMatchKind.AnyText;
        if (all.All(s => s.All(char.IsAsciiDigit))) return PatternMatchKind.Digits;
        if (all.All(s => s.All(char.IsAsciiLetter))) return PatternMatchKind.Word;
        if (all.All(s => (s[0] is '+' or '-' ? s[1..] : s) is { Length: > 0 } d && d.All(char.IsAsciiDigit))) return PatternMatchKind.Number;
        if (all.All(s => s.All(char.IsAsciiLetterOrDigit))) return PatternMatchKind.Alphanumeric;
        if (all.All(s => s.All(char.IsWhiteSpace))) return PatternMatchKind.Spaces;
        if (all.All(s => s.All(c => char.IsPunctuation(c) || char.IsSymbol(c)))) return PatternMatchKind.Punctuation;
        if (all.All(s => !s.Any(char.IsWhiteSpace))) return PatternMatchKind.NonSpace;
        return PatternMatchKind.AnyText;
    }

    private static List<(int Start, string Text)> Tokenize(string s)
    {
        var tokens = new List<(int, string)>();
        var i = 0;
        while (i < s.Length)
        {
            var start = i;
            var c = s[i];
            Func<char, bool> same = char.IsAsciiDigit(c) ? char.IsAsciiDigit
                : char.IsLetter(c) ? char.IsLetter
                : char.IsWhiteSpace(c) ? char.IsWhiteSpace
                : _ => false;
            i++;
            while (i < s.Length && same(s[i])) i++;
            tokens.Add((start, s[start..i]));
        }
        return tokens;
    }

    [RelayCommand]
    private void Undo()
    {
        _session = false;
        if (_undo.Count == 0) return;
        _redo.Push(Take());
        Restore(_undo.Pop());
    }

    [RelayCommand]
    private void Redo()
    {
        _session = false;
        if (_redo.Count == 0) return;
        _undo.Push(Take());
        Restore(_redo.Pop());
    }

    [RelayCommand]
    private void CopyRegex()
    {
        if (RegexPreview.Length > 0) CopyToClipboard?.Invoke(RegexPreview);
    }

    [RelayCommand]
    private void Next() => NextRequested?.Invoke(this, EventArgs.Empty);

    private Snapshot Take() => new(_trigger.Pattern, _base, _segments.Select(s => s.Copy()).ToList(), AnchorStart, AnchorEnd);

    private void Remember()
    {
        _undo.Push(Take());
        _redo.Clear();
    }

    private void Restore(Snapshot s)
    {
        _base = s.Base;
        _segments = s.Segments;
        _readingAnchors = true;
        AnchorStart = s.AnchorStart;
        AnchorEnd = s.AnchorEnd;
        _readingAnchors = false;
        SetPattern(s.Pattern);
        _lastBuilt = _base is null ? null : Build();
        UpdateParts();
    }

    // ------------------------------------------------------------------ building

    private void Rebuild()
    {
        var pattern = Build();
        _lastBuilt = pattern;
        SetPattern(pattern);
        UpdateParts();
    }

    private void SetPattern(string pattern)
    {
        _building = true;
        try { _trigger.Pattern = pattern; }
        finally { _building = false; }
        Test();
    }

    private string Build()
    {
        var text = _base ?? "";
        var sb = new StringBuilder();
        if (AnchorStart) sb.Append('^');
        var pos = 0;
        foreach (var s in _segments)
        {
            if (s.Start < pos || s.End > text.Length) continue;
            sb.Append(Escape(text[pos..s.Start]));
            sb.Append(Token(s));
            pos = s.End;
        }
        sb.Append(Escape(text[pos..]));
        if (AnchorEnd) sb.Append('$');
        return sb.ToString();
    }

    private static string Core(Segment s) => s.Kind switch
    {
        PatternMatchKind.Literal => Escape(s.Samples.FirstOrDefault() ?? ""),
        PatternMatchKind.Digits => "%d",
        PatternMatchKind.Number => "%n",
        PatternMatchKind.Word => "%w",
        PatternMatchKind.Alphanumeric => "%a",
        PatternMatchKind.Spaces => "%s",
        PatternMatchKind.Punctuation => "%p",
        PatternMatchKind.NonSpace => "%x",
        PatternMatchKind.List => "{" + string.Join('|', (s.ListItems ?? "").Split('|').Select(i => i.Trim()).Where(i => i.Length > 0)) + "}",
        _ => "*",
    };

    private static string Token(Segment s)
    {
        var core = Core(s);
        if (!s.Capture) return core;
        if (s.Name is { } name)
        {
            // &%d{name} captures into @name; * is &'s default wildcard. Lists and literals cannot follow &.
            if (s.AsVariable && s.Kind is not (PatternMatchKind.List or PatternMatchKind.Literal))
                return "&" + (s.Kind == PatternMatchKind.AnyText ? "" : core) + "{" + name + "}";
            return "($" + name + ":" + core + ")";
        }
        return "(" + core + ")";
    }

    /// <summary>Escapes zMUD pattern characters in literal text with <c>~</c>.</summary>
    public static string Escape(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c is '~' or '*' or '?' or '%' or '[' or '{' or '(' or ')' or '&' or '@' or '$' or '^') sb.Append('~');
            sb.Append(c);
        }
        return sb.ToString();
    }

    private void UpdateParts()
    {
        Parts.Clear();
        if (_base is null || !IsBuilt) return;
        var pos = 0;
        var color = 0;
        foreach (var s in _segments)
        {
            if (s.Start > pos) Parts.Add(new PatternPartViewModel(_base[pos..s.Start], null, false, 0));
            Parts.Add(new PatternPartViewModel(Token(s), _base[s.Start..s.End], true, color++ % 6, s.Start, s.Length) { Select = SelectPartCommand });
            pos = s.End;
        }
        if (pos < _base.Length) Parts.Add(new PatternPartViewModel(_base[pos..], null, false, 0));
    }

    // ------------------------------------------------------------------ tester

    private void Test()
    {
        Captures.Clear();
        var compiler = _compiler();
        var flags = _trigger.Flags;
        var result = TriggerTester.Test(compiler, _trigger.Pattern, _trigger.PatternType, flags, SampleText);
        RegexPreview = result.Regex ?? "";
        PatternError = result.Error;
        TestRecentLines(compiler, flags, result.Regex is not null);
        if (result.Regex is null || result.Error is not null)
        {
            IsMatch = false;
            MatchStatus = "Pattern error";
            return;
        }
        if (SampleText.Length == 0)
        {
            IsMatch = false;
            MatchStatus = "Enter a line from the MUD to test the pattern.";
            return;
        }
        IsMatch = result.IsMatch;
        MatchStatus = result.IsMatch ? "PATTERN MATCHES!" : "Pattern does not match";
        foreach (var line in PatternTesting.CaptureLines(result)) Captures.Add(line);
    }

    private void TestRecentLines(IPatternCompiler compiler, TriggerFlags flags, bool compiles)
    {
        RecentMatches.Clear();
        var lines = compiles && _trigger.Pattern.Length > 0 ? _recentLines() : [];
        foreach (var line in lines)
        {
            var result = TriggerTester.Test(compiler, _trigger.Pattern, _trigger.PatternType, flags, line);
            if (result.IsMatch) RecentMatches.Add(new RecentLineMatch(line, true, PatternTesting.Summary(result)) { Use = UseRecentMatchCommand });
        }
        RecentMatchStatus = lines.Count == 0 ? "" : $"{RecentMatches.Count} of {lines.Count} recent line{(lines.Count == 1 ? "" : "s")} match";
    }

    /// <summary>A matching recent line clicked: it becomes the sample text (the pattern is kept).</summary>
    [RelayCommand]
    private void UseRecentMatch(RecentLineMatch? match)
    {
        if (match is not null) SampleText = match.Text;
    }
}
