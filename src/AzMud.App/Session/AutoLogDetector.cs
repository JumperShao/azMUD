using System.Text.RegularExpressions;

namespace AzMud.App.Session;

/// <summary>
/// What <see cref="AutoLogDetector"/> saw during a login: the name prompt and the name typed at it, the password prompt
/// and the password typed at it. <see cref="ToString"/> leaves the password out.
/// </summary>
public sealed class AutoLogDetection(string namePrompt, string character, string passwordPrompt, string password)
{
    /// <summary>The MUD's text the name was typed at, e.g. <c>What be thy name, adventurer?</c>.</summary>
    public string NamePrompt { get; } = namePrompt;

    public string Character { get; } = character;

    /// <summary>The MUD's text the password was typed at, e.g. <c>Password:</c>.</summary>
    public string PasswordPrompt { get; } = passwordPrompt;

    public string Password { get; } = password;

    public override string ToString() => $"AutoLogDetection(\"{NamePrompt}\" → {Character}, \"{PasswordPrompt}\" → ***)";
}

/// <summary>
/// Watches a login as cMUD's AutoLog detection does: the prompts received from the MUD and the command lines typed. A
/// line typed in response to a prompt-like line (a prompt, a partial line ended by GA/EOR or the prompt timeout, or a line
/// ending with <c>:</c> or <c>?</c>) is a name candidate; when the next line is typed at a password prompt (the server
/// turned echo off, or the prompt says "pass…"), the candidate is the name and that line the password. The login counts
/// as done after <see cref="LinesAfterPassword"/> lines from the MUD, or at a prompt that is not a question (a game
/// prompt, a MOTD "press return"); another password prompt first (a wrong or retyped password) starts the password step
/// again. Then <see cref="LoginDetected"/> is raised, once.
/// </summary>
/// <remarks>Everything is kept in memory only. Single-threaded (the session's script thread).</remarks>
public sealed partial class AutoLogDetector
{
    /// <summary>Lines from the MUD after the password that confirm the login.</summary>
    public const int LinesAfterPassword = 5;

    /// <summary>Command lines after which detection gives up (the user is long past the login).</summary>
    public const int MaxInputs = 30;

    private string? _prompt;           // the last prompt-like text from the MUD, until the user answers it
    private string? _answered;         // the prompt just answered: its committed copy (with the echo) is not a new prompt
    private (string Prompt, string Text)? _candidate;  // the last line typed at a prompt that was not a password prompt
    private (string Prompt, string Text)? _name;
    private (string Prompt, string Text)? _password;
    private int _linesAfterPassword, _inputs;

    /// <summary>The login seen (null until it was detected).</summary>
    public AutoLogDetection? Result { get; private set; }

    /// <summary>A name and a password were typed and the login is waiting to be confirmed.</summary>
    public bool HasCredentials => _password is not null;

    /// <summary>Raised once, when the login was detected.</summary>
    public event Action<AutoLogDetection>? LoginDetected;

    /// <summary>Forgets everything (a new connection).</summary>
    public void Reset()
    {
        _prompt = _answered = null;
        _candidate = _name = _password = null;
        _linesAfterPassword = _inputs = 0;
        Result = null;
    }

    /// <summary>Text from the MUD: a completed line, or the current prompt (<paramref name="isPrompt"/>).</summary>
    /// <param name="passwordMode">The server has echo off (IAC WILL ECHO).</param>
    public void OnText(string text, bool isPrompt, bool passwordMode)
    {
        if (Result is not null || _inputs > MaxInputs) return;
        var trimmed = text.TrimEnd();
        if (_answered is { } answered)
        {
            _answered = null;
            // The prompt the user just answered, finished with the echo (or the server's newline): not a new prompt.
            if (!isPrompt && trimmed.StartsWith(answered, StringComparison.Ordinal)) return;
        }
        if (trimmed.Trim().Length == 0) return;

        var passwordPrompt = IsPromptLike(trimmed, isPrompt) && (passwordMode || IsPasswordPrompt(trimmed));
        if (_password is not null)
        {
            if (passwordPrompt || WrongPassword().IsMatch(trimmed))
            {
                // Asked again (retype, or it was wrong): the next password typed replaces it.
                _password = null;
                _prompt = passwordPrompt ? trimmed : null;
                return;
            }
            _linesAfterPassword++;
            if (_linesAfterPassword >= LinesAfterPassword || isPrompt && !IsQuestion(trimmed)) Complete();
            else _prompt = IsPromptLike(trimmed, isPrompt) ? trimmed : null;
            return;
        }
        _prompt = IsPromptLike(trimmed, isPrompt) ? trimmed : null;
    }

    /// <summary>A command line the user typed (before it is sent).</summary>
    /// <param name="passwordMode">The server has echo off: this is a password.</param>
    public void OnInput(string text, bool passwordMode)
    {
        if (Result is not null || ++_inputs > MaxInputs) return;
        var prompt = _prompt;
        _prompt = null;
        _answered = prompt;
        var line = text.TrimEnd('\r', '\n');
        if (line.Length == 0 || line.Contains('\n')) return;
        var isPassword = passwordMode || prompt is not null && IsPasswordPrompt(prompt);
        if (isPassword)
        {
            if (_candidate is not { } name || prompt is null && !passwordMode) return;
            _name = name;
            _password = (prompt ?? "Password:", line);
            _linesAfterPassword = 0;
        }
        else if (prompt is not null) _candidate = (prompt, line.Trim());
    }

    private void Complete()
    {
        if (_name is not { } name || _password is not { } password) return;
        Result = new AutoLogDetection(name.Prompt, name.Text, password.Prompt, password.Text);
        LoginDetected?.Invoke(Result);
    }

    private static bool IsQuestion(string text) => text.EndsWith(':') || text.EndsWith('?');

    private static bool IsPromptLike(string text, bool isPrompt) =>
        isPrompt || IsQuestion(text) || text.Length <= 80 && PasswordWord().IsMatch(text);

    /// <summary>A prompt that asks for a password: it mentions "pass" ("Password:", "Enter your passphrase"...).</summary>
    public static bool IsPasswordPrompt(string prompt) => PasswordText().IsMatch(prompt);

    [GeneratedRegex(@"pass", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PasswordText();

    /// <summary>A line that is no prompt or question but still asks for a password ("Enter your password").</summary>
    [GeneratedRegex(@"\bpass(word|phrase|wd|code)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PasswordWord();

    [GeneratedRegex(@"\b(wrong|incorrect|invalid|bad)\s+pass(word|phrase)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WrongPassword();
}
