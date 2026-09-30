using System.Text.RegularExpressions;
using AMud.Client;
using AMud.Core.Model;
using AMud.Core.Text;

namespace AMud.App.Session;

/// <summary>
/// Logs the character in when the profile says so (<see cref="OptionKey"/>, the sessions dialog's "Log in
/// automatically"), as cMUD's AutoLog triggers do: after connecting, the first name prompt ("By what name…",
/// "Login:", "Name:"…) gets <see cref="Profile.Character"/>, and the first password prompt, or the server switching
/// echo off after the name, gets <see cref="Profile.Password"/>. Both are sent raw (not echoed, no aliases).
/// </summary>
/// <remarks>
/// Like cMUD, it stops after the user has sent five commands (so a password is never sent into the game later),
/// after <see cref="Window"/> or once both were sent. MXP <c>&lt;USER&gt;</c>/<c>&lt;PASSWORD&gt;</c> (which the client
/// answers itself) count as sent. Runs on the session's script thread.
/// </remarks>
public sealed partial class AutoLogin
{
    /// <summary><see cref="Profile.Options"/> key: "1" to log in automatically.</summary>
    public const string OptionKey = "amud.autoLogin";

    /// <summary>How long after connecting prompts are answered.</summary>
    public static TimeSpan Window { get; set; } = TimeSpan.FromMinutes(2);

    private const int MaxUserCommands = 5;
    private const int MaxLines = 200;

    private readonly ClientSession _session;
    private bool _armed, _nameSent, _passwordSent;
    private int _userCommands, _lines;
    private DateTime _connectedAt;

    public AutoLogin(ClientSession session)
    {
        _session = session;
        session.Connected += (_, _) => Arm();
        session.Disconnected += (_, _) => _armed = false;
        session.LineAdded += (_, line) => OnText(line);
        session.PromptUpdated += (_, line) => OnText(line);
        session.EchoModeChanged += (_, passwordMode) =>
        {
            if (passwordMode && _armed && _nameSent && !_passwordSent) SendPassword();
        };
        session.MxpTagReceived += (_, tag) =>
        {
            if (tag.Tag == "USER") _nameSent = true;
            else if (tag.Tag == "PASSWORD") _passwordSent = true;
        };
    }

    /// <summary>The profile wants automatic login and has a character name.</summary>
    public static bool IsEnabled(Profile profile) =>
        profile.Options.TryGetValue(OptionKey, out var v) && v is "1" or "true" && !string.IsNullOrEmpty(profile.Character);

    /// <summary>What was sent so far (tests).</summary>
    public bool NameSent => _nameSent;

    public bool PasswordSent => _passwordSent;

    /// <summary>The user typed a command (after five, auto-login stops).</summary>
    public void OnUserInput()
    {
        if (_armed && ++_userCommands >= MaxUserCommands) _armed = false;
    }

    private void Arm()
    {
        _armed = IsEnabled(_session.Profile);
        _nameSent = _passwordSent = false;
        _userCommands = _lines = 0;
        _connectedAt = DateTime.UtcNow;
    }

    private void OnText(StyledLine? line)
    {
        if (!_armed || line is null || line.IsLocal) return;
        if (++_lines > MaxLines || DateTime.UtcNow - _connectedAt > Window)
        {
            _armed = false;
            return;
        }
        var text = line.Text.Trim();
        if (text.Length == 0 || text.Length > 120) return;
        if (!_passwordSent && _nameSent && PasswordPrompt().IsMatch(text)) SendPassword();
        else if (!_nameSent && NamePrompt().IsMatch(text)) SendName();
        else if (!_passwordSent && !_nameSent && _userCommands > 0 && PasswordPrompt().IsMatch(text))
            SendPassword(); // the name prompt was not recognised and the user typed the name
    }

    private void SendName()
    {
        _nameSent = true;
        _session.SendRaw(_session.Profile.Character + "\r\n");
    }

    private void SendPassword()
    {
        _passwordSent = true;
        if (_session.Profile.Password is { Length: > 0 } password) _session.SendRaw(password + "\r\n");
        if (_nameSent) _armed = false;
    }

    [GeneratedRegex(@"(?ix)(\bwhat\s+is\s+your\s+name|\bby\s+what\s+name|\benter\s+(your\s+)?(character'?s?\s+|account\s+)?name|\b(user\s*name|login|account(\s+name)?|character(\s+name)?|name)\s*[:?>]\s*$)",
        RegexOptions.CultureInvariant)]
    private static partial Regex NamePrompt();

    [GeneratedRegex(@"(?i)\bpass(word|phrase)\b[^:?>]{0,40}[:?>]?\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex PasswordPrompt();
}
