using AMud.App.Input;
using AMud.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AMud.App.ViewModels;

/// <summary>State and behaviour of the command line: history, tab completion, password mode.</summary>
public sealed partial class CommandInputViewModel(Action<string> submit, int historySize = 500)
    : ViewModelBase, ICommandLineController, ICommandLineEditor, ICommandLineText
{
    private IReadOnlyList<string>? _candidates;
    private int _candidateIndex;
    private string _beforeWord = "", _afterCaret = "";
    private string? _lastCompletion;
    private int _lastCaret;
    private bool _outputOnly;

    public CommandHistory History { get; } = new(historySize);

    public WordCompletionIndex Words { get; } = new();

    /// <summary>
    /// The session's profile, for Tab completion from its tab-completion words (#TAB, <see cref="TabWord"/>) and alias
    /// expansion. Null (or returning null): only the words of the MUD output are completed.
    /// </summary>
    public Func<Profile?>? ProfileSource { get; set; }

    /// <summary>zMUD behaviour: keep the sent command in the box, selected.</summary>
    public bool KeepSelected { get; set; }

    /// <summary>Tab also completes words from the MUD output after the tab words (the <c>TabOutputWords</c> preference; Shift+Tab always does).</summary>
    public bool CompleteFromOutput { get; set; } = true;

    /// <summary>Words completed from the MUD output with Shift+Tab are lower-cased (cMUD's <c>ForceLower</c>).</summary>
    public bool LowerCaseOutputCompletions { get; set; }

    /// <summary>Server turned echo off (password prompt): mask the text and keep it out of history.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PasswordChar), nameof(Watermark))]
    public partial bool IsPasswordMode { get; set; }

    public char PasswordChar => IsPasswordMode ? '•' : '\0';

    /// <summary>The current command-line text (kept up to date by the view).</summary>
    public string Text { get; private set; } = "";

    public event EventHandler<CommandLineReplace>? TextReplaceRequested;

    public void TextChanged(string text) => Text = text;

    /// <summary>Replaces the command-line text (#INPUT, Append macros), optionally selecting it.</summary>
    public void SetText(string text, bool selectAll = false)
    {
        _candidates = null;
        Text = text;
        TextReplaceRequested?.Invoke(this, new CommandLineReplace(text, selectAll));
    }

    public void SubmitText(string text)
    {
        var result = Submit(text);
        SetText(result.Text, result.SelectAll);
    }

    public string Watermark => IsPasswordMode ? "Password (hidden, not stored in history)" : "Type a command — Enter to send, Shift+Enter for a new line";

    public SubmitResult Submit(string text)
    {
        _candidates = null;
        var password = IsPasswordMode;
        if (password) History.ResetNavigation();
        else History.Add(text);
        submit(text);
        return password || !KeepSelected ? new SubmitResult("", false) : new SubmitResult(text, text.Length > 0);
    }

    public string? NavigateHistory(string current, bool older)
    {
        if (IsPasswordMode) return null;
        _candidates = null;
        return older ? History.Previous(current) : History.Next();
    }

    public string? SearchHistory(string current, bool older)
    {
        if (IsPasswordMode) return null;
        _candidates = null;
        return older ? History.SearchPrevious(current) : History.SearchNext();
    }

    /// <summary>
    /// Tab completion as in cMUD (help, "Tab Completion" and "Tab completion changes", KB 2787/2859): Tab completes the
    /// word before the caret from the tab-completion words (#TAB) first, then from the words of the MUD output (most
    /// recent first); Shift-Tab (<paramref name="outputOnly"/>) uses the MUD output only. Pressing it again cycles to the
    /// next candidate. A whole tab word with a Value expands to that value ("zugg" → "tell zugg", also as the second Tab
    /// after "z" → "Zugg"); a command line that is just an alias name expands to the alias's script, unless a tab word has
    /// that name.
    /// </summary>
    public CommandLineEdit? Complete(string text, int caret, bool outputOnly)
    {
        if (IsPasswordMode) return null;
        caret = Math.Clamp(caret, 0, text.Length);
        var profile = outputOnly ? null : ProfileSource?.Invoke();
        var continuing = _candidates is { Count: > 0 } && text == _lastCompletion && caret == _lastCaret && outputOnly == _outputOnly;
        if (continuing && FindTabWord(profile, _candidates![_candidateIndex]) is { Value: { Length: > 0 } cycledValue })
        {
            // cMUD: 'z', Tab → "Zugg", Tab again → the word's value.
            _candidates = null;
            return Replace(_beforeWord, cycledValue, _afterCaret);
        }
        if (!continuing)
        {
            var start = caret;
            while (start > 0 && (char.IsLetterOrDigit(text[start - 1]) || text[start - 1] is '_' or '\'' or '-')) start--;
            var prefix = text[start..caret];
            if (profile is not null && prefix.Length > 0)
            {
                var tabWord = FindTabWord(profile, prefix);
                if (tabWord is { Value: { Length: > 0 } value })
                {
                    _candidates = null;
                    return Replace(text[..start], value, text[caret..]);
                }
                if (tabWord is null && start == 0 && text[caret..].Trim().Length == 0 &&
                    profile.Active<Alias>().FirstOrDefault(a => string.Equals(a.Name, prefix, StringComparison.OrdinalIgnoreCase)) is { Script.Length: > 0 } alias)
                {
                    _candidates = null;
                    return Replace("", alias.Script, "");
                }
            }
            if (prefix.Length == 0) return null;
            _candidates = Candidates(profile, prefix, fromOutput: outputOnly || CompleteFromOutput, lower: outputOnly && LowerCaseOutputCompletions);
            if (_candidates.Count == 0) return null;
            _beforeWord = text[..start];
            _afterCaret = text[caret..];
            _outputOnly = outputOnly;
            _candidateIndex = 0;
        }
        else
        {
            _candidateIndex = (_candidateIndex + 1) % _candidates!.Count;
        }

        var word = _candidates![_candidateIndex];
        _lastCompletion = _beforeWord + word + _afterCaret;
        _lastCaret = _beforeWord.Length + word.Length;
        return new CommandLineEdit(_lastCompletion, _lastCaret);
    }

    /// <summary>The completions of <paramref name="prefix"/>: the profile's tab words (in order) first, then the output's words.</summary>
    private List<string> Candidates(Profile? profile, string prefix, bool fromOutput = true, bool lower = false)
    {
        var list = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (profile is not null)
            foreach (var tab in profile.Active<TabWord>())
                if (tab.Name.Length > prefix.Length && tab.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && seen.Add(tab.Name))
                    list.Add(tab.Name);
        if (!fromOutput) return list;
        foreach (var word in Words.Complete(prefix))
        {
            // Lower-cased completions keep what was typed, so only the completed part changes case.
            var completed = lower ? prefix + word[prefix.Length..].ToLowerInvariant() : word;
            if (seen.Add(completed)) list.Add(completed);
        }
        return list;
    }

    private static TabWord? FindTabWord(Profile? profile, string word) =>
        profile?.Active<TabWord>().FirstOrDefault(t => string.Equals(t.Name, word, StringComparison.OrdinalIgnoreCase));

    private CommandLineEdit Replace(string before, string word, string after)
    {
        _lastCompletion = null;
        return new CommandLineEdit(before + word + after, before.Length + word.Length);
    }

    public void TextEdited()
    {
        _candidates = null;
        History.ResetNavigation();
    }
}
