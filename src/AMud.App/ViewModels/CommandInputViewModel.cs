using AMud.App.Input;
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

    public CommandHistory History { get; } = new(historySize);

    public WordCompletionIndex Words { get; } = new();

    /// <summary>zMUD behaviour: keep the sent command in the box, selected.</summary>
    public bool KeepSelected { get; set; } = true;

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

    public CommandLineEdit? Complete(string text, int caret, bool backwards)
    {
        if (IsPasswordMode) return null;
        caret = Math.Clamp(caret, 0, text.Length);
        var continuing = _candidates is { Count: > 0 } && text == _lastCompletion && caret == _lastCaret;
        if (!continuing)
        {
            var start = caret;
            while (start > 0 && (char.IsLetterOrDigit(text[start - 1]) || text[start - 1] is '_' or '\'' or '-')) start--;
            var prefix = text[start..caret];
            if (prefix.Length == 0) return null;
            _candidates = Words.Complete(prefix);
            if (_candidates.Count == 0) return null;
            _beforeWord = text[..start];
            _afterCaret = text[caret..];
            _candidateIndex = backwards ? _candidates.Count - 1 : 0;
        }
        else
        {
            _candidateIndex = (_candidateIndex + (backwards ? -1 : 1) + _candidates!.Count) % _candidates.Count;
        }

        var word = _candidates![_candidateIndex];
        _lastCompletion = _beforeWord + word + _afterCaret;
        _lastCaret = _beforeWord.Length + word.Length;
        return new CommandLineEdit(_lastCompletion, _lastCaret);
    }

    public void TextEdited()
    {
        _candidates = null;
        History.ResetNavigation();
    }
}
