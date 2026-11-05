using AzMud.App.Input;
using AzMud.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AzMud.App.ViewModels;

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

    /// <summary>
    /// Tab on a command line that is just an alias's name replaces it with the alias's script (cMUD's "Expand Aliases with
    /// tab completion", off by default: "feature is now OFF by default").
    /// </summary>
    public bool ExpandAliases { get; set; }

    /// <summary>Words completed from the MUD output with Shift+Tab are lower-cased (cMUD's <c>ForceLower</c>).</summary>
    public bool LowerCaseOutputCompletions { get; set; }

    /// <summary>
    /// Up with text typed recalls the last command starting with it (cMUD: "Enter the first few letters of a previous
    /// command and press the Up-Arrow key"); off, Up always walks the whole history (azMUD's <c>HistoryPrefix</c>).
    /// </summary>
    public bool PrefixRecall { get; set; } = true;

    /// <summary>The column the command line beeps at when typing reaches it (cMUD's <c>BellColumn</c>; 0 or less: off).</summary>
    public int BellColumn { get; set; } = -1;

    /// <summary>Beeps (set by the session: its sound player).</summary>
    public Action? Bell { get; set; }

    /// <summary>
    /// Focuses the window (session tab) of that name, for <c>name:</c> + Tab (cMUD: "Typing zugg: and pressing TAB will
    /// give the zugg window focus"); false when there is none.
    /// </summary>
    public Func<string, bool>? FocusWindow { get; set; }

    /// <summary>The focus character (cMUD's <c>:</c>, Preferences › Special characters).</summary>
    public char FocusChar { get; set; } = ':';

    /// <summary>The history character (cMUD's <c>!</c>) for <c>!k</c> + Tab.</summary>
    public char HistoryChar { get; set; } = '!';

    /// <summary>
    /// Resolves a history reference (the text after the history character: <c>!</c>, a number or the start of a
    /// command) to the command, as the engine's <c>!</c> history does; null when nothing matches.
    /// </summary>
    public Func<string, string?>? ResolveHistory { get; set; }

    /// <summary>Where the caret is in <see cref="Text"/>.</summary>
    public int Caret { get; private set; }

    /// <summary>The caret's column on its line, from 1 (cMUD's "Show column number" in the status bar).</summary>
    [ObservableProperty] public partial int CaretColumn { get; private set; } = 1;

    /// <summary>Server turned echo off (password prompt): mask the text and keep it out of history.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PasswordChar), nameof(Watermark))]
    public partial bool IsPasswordMode { get; set; }

    public char PasswordChar => IsPasswordMode ? '•' : '\0';

    /// <summary>The current command-line text (kept up to date by the view).</summary>
    public string Text { get; private set; } = "";

    public event EventHandler<CommandLineReplace>? TextReplaceRequested;

    public void TextChanged(string text)
    {
        var before = LastLineLength(Text);
        Text = text;
        if (Caret > text.Length) CaretMoved(text.Length);
        // cMUD's bell column: a beep when typing reaches the column.
        if (BellColumn > 0 && before < BellColumn && LastLineLength(text) >= BellColumn && !IsPasswordMode) Bell?.Invoke();
    }

    public void CaretMoved(int caret)
    {
        Caret = Math.Clamp(caret, 0, Text.Length);
        CaretColumn = Caret - (Caret == 0 ? 0 : Text.LastIndexOf('\n', Caret - 1) + 1) + 1;
    }

    private static int LastLineLength(string text) => text.Length - (text.LastIndexOf('\n') + 1);

    /// <summary>Replaces the command-line text (#INPUT, Append macros), optionally selecting it.</summary>
    public void SetText(string text, bool selectAll = false)
    {
        _candidates = null;
        Text = text;
        TextReplaceRequested?.Invoke(this, new CommandLineReplace(text, selectAll));
    }

    /// <summary>Inserts <paramref name="text"/> at the caret (the colour picker); the caret goes after it.</summary>
    public void InsertAtCaret(string text)
    {
        _candidates = null;
        var caret = Math.Clamp(Caret, 0, Text.Length);
        Text = Text[..caret] + text + Text[caret..];
        Caret = caret + text.Length;
        TextReplaceRequested?.Invoke(this, new CommandLineReplace(Text, false, Caret));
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

    /// <summary>
    /// Up / Down, as in cMUD: Up recalls the previous command, or with text typed the last command starting with it
    /// (<see cref="PrefixRecall"/>); Down walks back, and with text typed and no recall under way stores the text in the
    /// history without sending it and clears the line ("pressing Down-arrow will store the command in the command history
    /// without sending it").
    /// </summary>
    public string? NavigateHistory(string current, bool older)
    {
        if (IsPasswordMode) return null;
        _candidates = null;
        if (History.IsSearching) return older ? History.SearchPrevious(current) : History.SearchNext();
        if (older)
            return PrefixRecall && !History.IsNavigating && current.Trim().Length > 0 && !current.Contains('\n')
                ? History.SearchPrevious(current)
                : History.Previous(current);
        return History.IsNavigating ? History.Next() : StoreInHistory(current);
    }

    /// <summary>Alt+Down, and Down on a typed line: the text goes into the history unsent and the line is cleared.</summary>
    public string? StoreInHistory(string current)
    {
        if (IsPasswordMode || current.Trim().Length == 0) return null;
        _candidates = null;
        History.Add(current);
        return "";
    }

    /// <summary>
    /// The help topic for F1 (cMUD: "F1 help on command line word"): the word at the caret with its <c>#</c>, <c>%</c> or
    /// <c>@</c>, else the line's first word; null when the line is empty (the reference's index).
    /// </summary>
    public string? HelpTopicAtCaret()
    {
        var text = Text;
        static bool Word(char c) => char.IsLetterOrDigit(c) || c is '_' or '#' or '%' or '@' or '.';
        var caret = Math.Clamp(Caret, 0, text.Length);
        var start = caret;
        while (start > 0 && Word(text[start - 1])) start--;
        var end = caret;
        while (end < text.Length && Word(text[end])) end++;
        var word = text[start..end].Trim('.');
        // Inside "#show %len(@x)" the caret may sit on "len(": keep the function's %.
        if (word.Length == 0)
        {
            var first = text.TrimStart();
            var stop = 0;
            while (stop < first.Length && Word(first[stop])) stop++;
            word = first[..stop].Trim('.');
        }
        if (word.StartsWith('@')) word = word.TrimStart('@');
        return word.Length == 0 ? null : word;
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
    /// after "z" → "Zugg"); with <see cref="ExpandAliases"/>, a command line that is just an alias name expands to the alias's
    /// script, unless a tab word has that name.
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
        if (!continuing && CompleteSpecial(text, caret) is { } special) return special;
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
                if (ExpandAliases && tabWord is null && start == 0 && text[caret..].Trim().Length == 0 &&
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

    /// <summary>
    /// cMUD's other Tab expansions: <c>!k</c> + Tab puts the last command starting with k (or <c>!3</c> the third, <c>!!</c>
    /// the last) on the command line for editing; <c>name:</c> + Tab focuses the window called name and clears the line.
    /// </summary>
    private CommandLineEdit? CompleteSpecial(string text, int caret)
    {
        if (caret != text.Length) return null;
        var line = text.Trim();
        if (line.Length > 1 && line[0] == HistoryChar && !char.IsWhiteSpace(line[1]) && ResolveHistory?.Invoke(line[1..]) is { } recalled)
        {
            _candidates = null;
            return Replace("", recalled, "");
        }
        if (line.Length > 1 && line[^1] == FocusChar && line[..^1] is var name && name.All(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.')
            && FocusWindow?.Invoke(name) == true)
        {
            _candidates = null;
            return Replace("", "", "");
        }
        return null;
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

    /// <summary>Opens the command editor on the text (the session shows it); null: there is none.</summary>
    public Action<string>? ShowEditor { get; set; }

    /// <summary>Ctrl+Shift+Enter: cMUD's command editor on the command line's text (not for a password).</summary>
    public bool OpenEditor(string text)
    {
        if (ShowEditor is not { } show || IsPasswordMode) return false;
        _candidates = null;
        show(text);
        return true;
    }

    public void TextEdited()
    {
        _candidates = null;
        History.ResetNavigation();
    }
}
