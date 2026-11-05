using System.Text.RegularExpressions;
using AzMud.App.Controls;
using AzMud.App.Output;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// Find in scrollback (⌘F): an incremental search of the output buffer as the query is typed, every match
/// highlighted, Next/Previous (Enter / Shift+Enter, ⌘G / ⇧⌘G) moving through them and wrapping, optional regex and
/// case matching. The newest match is selected first; Previous goes back in time.
/// </summary>
public sealed partial class FindViewModel : ViewModelBase
{
    /// <summary>The most matches counted.</summary>
    public const int MaxMatches = 10_000;

    private readonly OutputBuffer _buffer;
    private List<OutputMatch>? _matches;
    private bool _recountQueued;

    public FindViewModel(OutputBuffer buffer)
    {
        _buffer = buffer;
        buffer.Changed += (_, e) =>
        {
            if (e.Change is OutputBufferChange.ScrollToEndRequested || !IsOpen || Pattern is null) return;
            _matches = null;
            if (Current is { } c && !_buffer.Contains(c.Line)) Current = null;
            QueueRecount();
        };
    }

    [ObservableProperty] public partial bool IsOpen { get; set; }

    [ObservableProperty] public partial string Query { get; set; } = "";

    [ObservableProperty] public partial bool MatchCase { get; set; }

    [ObservableProperty] public partial bool UseRegex { get; set; }

    /// <summary>The pattern highlighted in the output (null while closed, empty or invalid).</summary>
    [ObservableProperty] public partial Regex? Pattern { get; set; }

    /// <summary>The selected match.</summary>
    [ObservableProperty] public partial OutputMatch? Current { get; set; }

    [ObservableProperty] public partial string Summary { get; set; } = "";

    /// <summary>The query is not a valid regular expression.</summary>
    [ObservableProperty] public partial bool HasError { get; set; }

    /// <summary>Raised when the view should focus the search box.</summary>
    public event Action? FocusRequested;

    /// <summary>Raised when the view should scroll a match into view.</summary>
    public event Action<OutputMatch>? RevealRequested;

    public int MatchCount => Matches().Count;

    /// <summary>Opens the find bar (or focuses it again).</summary>
    [RelayCommand]
    public void Open()
    {
        IsOpen = true;
        Rebuild(selectNewest: Current is null);
        FocusRequested?.Invoke();
    }

    [RelayCommand]
    public void Close()
    {
        IsOpen = false;
        Pattern = null;
        Current = null;
        _matches = null;
    }

    /// <summary>The next (newer) match, wrapping to the oldest.</summary>
    [RelayCommand]
    public void Next() => Move(forward: true);

    /// <summary>The previous (older) match, wrapping to the newest.</summary>
    [RelayCommand]
    public void Previous() => Move(forward: false);

    partial void OnQueryChanged(string value) => Rebuild(selectNewest: true);
    partial void OnMatchCaseChanged(bool value) => Rebuild(selectNewest: false);
    partial void OnUseRegexChanged(bool value) => Rebuild(selectNewest: true);

    private void Rebuild(bool selectNewest)
    {
        _matches = null;
        HasError = false;
        if (!IsOpen || Query.Length == 0)
        {
            Pattern = null;
            Current = null;
            Summary = "";
            return;
        }
        var options = RegexOptions.CultureInvariant | (MatchCase ? RegexOptions.None : RegexOptions.IgnoreCase);
        try
        {
            Pattern = new Regex(UseRegex ? Query : Regex.Escape(Query), options, TimeSpan.FromMilliseconds(200));
        }
        catch (ArgumentException)
        {
            Pattern = null;
            Current = null;
            HasError = true;
            Summary = "Invalid pattern";
            return;
        }
        var matches = Matches();
        if (matches.Count == 0) Current = null;
        else if (selectNewest || Current is not { } c || matches.IndexOf(c) < 0)
        {
            // Keep the selection on the same line when the query grows; otherwise the newest match.
            var keep = Current is { } cur ? matches.LastOrDefault(m => m.Line <= cur.Line) : default;
            Current = selectNewest && Current is not null && keep.Length > 0 ? keep : matches[^1];
            RevealRequested?.Invoke(Current.Value);
        }
        UpdateSummary();
    }

    private void Move(bool forward)
    {
        if (!IsOpen)
        {
            Open();
            return;
        }
        var matches = Matches();
        if (matches.Count == 0) return;
        int index;
        if (Current is not { } c) index = forward ? 0 : matches.Count - 1;
        else
        {
            var i = matches.BinarySearch(c, MatchOrder.Instance);
            if (i >= 0) index = forward ? i + 1 : i - 1;
            else
            {
                i = ~i; // the first match after c
                index = forward ? i : i - 1;
            }
            index = (index % matches.Count + matches.Count) % matches.Count;
        }
        Current = matches[index];
        RevealRequested?.Invoke(matches[index]);
        UpdateSummary();
    }

    private List<OutputMatch> Matches()
    {
        if (_matches is not null) return _matches;
        var list = new List<OutputMatch>();
        if (Pattern is { } pattern)
        {
            try
            {
                for (var line = _buffer.FirstIndex; line < _buffer.EndIndex && list.Count < MaxMatches; line++)
                    foreach (Match m in pattern.Matches(_buffer[line].Text))
                    {
                        if (m.Length == 0) continue;
                        list.Add(new OutputMatch(line, m.Index, m.Length));
                        if (list.Count >= MaxMatches) break;
                    }
            }
            catch (RegexMatchTimeoutException)
            {
                HasError = true;
            }
        }
        return _matches = list;
    }

    private void UpdateSummary()
    {
        var matches = Matches();
        if (matches.Count == 0)
        {
            Summary = HasError ? "Pattern too slow" : "No matches";
            return;
        }
        var total = matches.Count >= MaxMatches ? $"{MaxMatches:N0}+" : matches.Count.ToString("N0");
        var index = Current is { } c ? matches.IndexOf(c) : -1;
        Summary = index >= 0 ? $"{index + 1:N0} of {total}" : $"{total} matches";
    }

    private void QueueRecount()
    {
        if (_recountQueued) return;
        _recountQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _recountQueued = false;
            if (IsOpen) UpdateSummary();
        }, DispatcherPriority.Background);
    }

    private sealed class MatchOrder : IComparer<OutputMatch>
    {
        public static readonly MatchOrder Instance = new();

        public int Compare(OutputMatch a, OutputMatch b) => a.Line != b.Line ? a.Line.CompareTo(b.Line) : a.Start.CompareTo(b.Start);
    }
}
