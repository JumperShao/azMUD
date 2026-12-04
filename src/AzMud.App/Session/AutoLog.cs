using System.Text;
using System.Text.RegularExpressions;
using AzMud.Client;
using AzMud.Core.Model;

namespace AzMud.App.Session;

/// <summary>
/// cMUD's automatic login: triggers in a class folder called <see cref="ClassName"/> (for example the pattern
/// <c>^What be thy name, adventurer~?</c> running <c>#CH</c> and <c>^Password:</c> running <c>#PW</c>; #CH and #PW send the
/// session's <see cref="Profile.Character"/> and <see cref="Profile.Password"/>). This class runs the class for a session:
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>On connect the class is enabled when the session's "Log in automatically" is on (<see cref="IsEnabled"/>), and
/// disabled once the user has sent <see cref="MaxCommands"/> command lines, so the password is never sent into the game.
/// While the character and password are blank a class whose triggers use them stays off (they would send empty lines).</item>
/// <item>A profile with a character and a password but no class (profiles of older azMUD versions, credentials typed in the
/// sessions dialog, sessions imported from cMUD's list) gets <see cref="CreateDefaultClass">default triggers</see>.</item>
/// <item>While the character and password are blank, an <see cref="AutoLogDetector"/> watches the login. From the second
/// connection on (the first is usually character creation) or after <see cref="DetectNow"/>, a detected login raises
/// <see cref="LoginDetected"/> (the app shows the wizard, which calls <see cref="CreateClass"/>); on the first connection it
/// raises <see cref="LoginObserved"/> (the app offers to set it up right away). <see cref="NeverKey"/> turns detection off.</item>
/// </list>
/// Runs on the session's script thread. Imported cMUD packages that already have an AutoLog class (in any folder) work as
/// they are.
/// </remarks>
public sealed partial class AutoLog
{
    /// <summary>The class folder cMUD keeps the auto-login triggers in.</summary>
    public const string ClassName = "AutoLog";

    /// <summary>
    /// <see cref="Profile.Options"/> key of the sessions dialog's "Log in automatically": "0" off; "1" or missing on (as in
    /// cMUD, so a package with an AutoLog class logs in without further setup).
    /// </summary>
    public const string OptionKey = "azmud.autoLogin";

    /// <summary><see cref="Profile.Options"/> key: "1" when the user chose "Never" for this session.</summary>
    public const string NeverKey = "azmud.autolog.never";

    /// <summary><see cref="Profile.Options"/> key: "1" to detect the login on the next connection even if it is the first.</summary>
    public const string DetectKey = "azmud.autolog.detect";

    /// <summary><see cref="Profile.Options"/> key: connections made while the credentials were blank (detection starts at 2).</summary>
    public const string ConnectionsKey = "azmud.autolog.connections";

    /// <summary>The output link that starts the wizard right away ("set it up now").</summary>
    public const string DetectNowLink = "azmud:autolog-detect";

    /// <summary>Command lines after which the class disables itself for the rest of the connection.</summary>
    public const int MaxCommands = 5;

    private readonly ClientSession _session;
    private readonly AutoLogDetector _detector = new();
    private bool _armed;

    public AutoLog(ClientSession session)
    {
        _session = session;
        session.Connected += (_, _) => OnConnected();
        session.Disconnected += (_, _) =>
        {
            IsDetecting = false;
            _detector.Reset();
        };
        session.LineAdded += (_, line) =>
        {
            if (IsDetecting && !line.IsLocal) _detector.OnText(line.Text, isPrompt: false, _session.IsPasswordMode);
        };
        session.PromptUpdated += (_, line) =>
        {
            if (IsDetecting && line is { IsLocal: false }) _detector.OnText(line.Text, isPrompt: true, _session.IsPasswordMode);
        };
        _detector.LoginDetected += OnDetected;
    }

    public Profile Profile => _session.Profile;

    /// <summary>A login was detected and the user should be asked whether to create the triggers (the wizard).</summary>
    public event EventHandler<AutoLogDetection>? LoginDetected;

    /// <summary>A login was seen on the first connection: detection would wait for the next one (offer "detect now").</summary>
    public event EventHandler<AutoLogDetection>? LoginObserved;

    /// <summary>Command lines the user sent since connecting.</summary>
    public int CommandsSent { get; private set; }

    /// <summary>The login of this connection is being watched.</summary>
    public bool IsDetecting { get; private set; }

    /// <summary>What detection saw on this connection (null until a login was detected).</summary>
    public AutoLogDetection? Observed => _detector.Result;

    /// <summary>The user typed a command line (the session calls this before sending it).</summary>
    public void OnUserInput(string text)
    {
        if (IsDetecting) _detector.OnInput(text, _session.IsPasswordMode);
        var before = CommandsSent;
        CommandsSent += Math.Max(1, text.Count(c => c == '\n') + 1);
        if (before < MaxCommands && CommandsSent >= MaxCommands && FindClass(Profile) is { Enabled: true } cls)
        {
            cls.SetEnabledTree(false); // cMUD: disabled after five command lines, enabled again on the next connect
            _session.NotifySettingsChanged(cls);
        }
    }

    /// <summary>
    /// "Detect now": shows the wizard for the login already seen on this connection, or watches this login (or the next
    /// connection's, when not connected) even if it is the first. Clears "Never" and turns "Log in automatically" on.
    /// </summary>
    /// <returns>True when the wizard was shown or this connection's login is watched; false when the next one will be.</returns>
    public bool DetectNow()
    {
        Profile.Options.Remove(NeverKey);
        Profile.Options[OptionKey] = "1";
        _armed = true;
        if (_detector.Result is { } seen)
        {
            LoginDetected?.Invoke(this, seen);
            return true;
        }
        if (_session.IsConnected && HasBlankCredentials(Profile))
        {
            IsDetecting = true;
            return true;
        }
        Profile.Options[DetectKey] = "1";
        return false;
    }

    private void OnConnected()
    {
        var profile = Profile;
        CommandsSent = 0;
        _detector.Reset();
        _armed = IsDetecting = false;
        var enabled = IsEnabled(profile);
        var blank = HasBlankCredentials(profile);
        var cls = FindClass(profile);
        var changed = false;
        if (enabled && !blank && cls is null)
        {
            cls = CreateDefaultClass(profile);
            changed = true;
        }
        if (cls is not null)
        {
            var on = enabled && !(blank && UsesCredentials(cls));
            changed |= cls.Enabled != on;
            cls.SetEnabledTree(on); // a folder toggle writes its whole subtree; a bare Enabled change would leave
                                    // the auto-login triggers on now that an item only reads its own switch
            if (changed) _session.NotifySettingsChanged(cls);
        }
        if (!enabled || !blank || IsNever(profile)) return;
        var count = profile.Options.TryGetValue(ConnectionsKey, out var v) && int.TryParse(v, out var n) ? n + 1 : 1;
        profile.Options[ConnectionsKey] = Math.Min(count, 99).ToString(System.Globalization.CultureInfo.InvariantCulture);
        IsDetecting = true;
        _armed = count >= 2 || profile.Options.Remove(DetectKey);
    }

    private void OnDetected(AutoLogDetection detection)
    {
        if (_armed) LoginDetected?.Invoke(this, detection);
        else LoginObserved?.Invoke(this, detection);
    }

    // ------------------------------------------------------------------ the profile's AutoLog class

    /// <summary>"Log in automatically" is on (the option is not "0").</summary>
    public static bool IsEnabled(Profile profile) =>
        !profile.Options.TryGetValue(OptionKey, out var v) || v is not ("0" or "false");

    /// <summary>
    /// Turns "Log in automatically" on or off. Off disables the AutoLog class right away; on enables it at the next
    /// connect (not in the middle of a session, where a prompt could make it send the password into the game).
    /// </summary>
    public static void SetEnabled(Profile profile, bool enabled)
    {
        profile.Options[OptionKey] = enabled ? "1" : "0";
        if (!enabled && FindClass(profile) is { } cls) cls.SetEnabledTree(false);
    }

    /// <summary>The user chose "Never" for this session.</summary>
    public static bool IsNever(Profile profile) => profile.Options.TryGetValue(NeverKey, out var v) && v == "1";

    /// <summary>"Never for this session": no more detection (<see cref="DetectNow"/> or the sessions dialog turn it on again).</summary>
    public static void SetNever(Profile profile)
    {
        profile.Options[NeverKey] = "1";
        profile.Options.Remove(DetectKey);
    }

    /// <summary>Clears "Never" and detects the login on the next connection, even if it is the first.</summary>
    public static void DetectOnNextConnection(Profile profile)
    {
        profile.Options.Remove(NeverKey);
        profile.Options[DetectKey] = "1";
    }

    public static bool HasBlankCredentials(Profile profile) =>
        string.IsNullOrEmpty(profile.Character) && string.IsNullOrEmpty(profile.Password);

    /// <summary>The AutoLog class (in any folder, any case: cMUD packages call it "autolog"), or null.</summary>
    public static ClassFolder? FindClass(Profile profile) =>
        profile.All<ClassFolder>().FirstOrDefault(c => string.Equals(c.Name, ClassName, StringComparison.OrdinalIgnoreCase));

    /// <summary>Some trigger of the class sends the stored character or password (#CH, #PW, %char, %pass).</summary>
    public static bool UsesCredentials(ClassFolder cls) =>
        cls.Descendants().OfType<Trigger>().Any(t => CredentialScript().IsMatch(t.Script));

    /// <summary>
    /// Creates the AutoLog class (or updates it: its triggers that send the credentials are replaced) with a trigger per
    /// prompt, fills in the character and password (saved in the credential store when the profile is saved, never in the
    /// profile file) and turns "Log in automatically" on. The class stays disabled until the next connect, since this
    /// login is already done.
    /// </summary>
    public static ClassFolder CreateClass(Profile profile, string namePattern, string character, string passwordPattern, string password)
    {
        profile.Character = character.Trim();
        profile.Password = password;
        profile.SavePassword = true;
        var cls = FindClass(profile) ?? profile.Root.Add(new ClassFolder { Name = ClassName });
        foreach (var old in cls.Children.OfType<Trigger>().Where(t => CredentialScript().IsMatch(t.Script)).ToList()) cls.Remove(old);
        if (namePattern.Trim().Length > 0) cls.Add(PromptTrigger(namePattern.Trim(), "#CH"));
        if (passwordPattern.Trim().Length > 0) cls.Add(PromptTrigger(passwordPattern.Trim(), "#PW"));
        cls.Enabled = false;
        profile.Options[OptionKey] = "1";
        profile.Options.Remove(NeverKey);
        profile.Options.Remove(DetectKey);
        profile.Options.Remove(ConnectionsKey);
        return cls;
    }

    /// <summary>
    /// The AutoLog class for a profile that has a character and password but no class: triggers for the usual name
    /// prompts ("By what name…", "What be thy name…", "Login:", "Name:"…) and password prompts, which is what older azMUD
    /// versions answered. Enabled.
    /// </summary>
    public static ClassFolder CreateDefaultClass(Profile profile)
    {
        var cls = profile.Root.Add(new ClassFolder { Name = ClassName });
        cls.Add(new Trigger
        {
            Pattern = DefaultNamePattern,
            PatternType = TriggerPatternType.Regex,
            Flags = TriggerFlags.OnLine | TriggerFlags.OnPrompt,
            Script = "#CH",
        });
        cls.Add(new Trigger
        {
            Pattern = DefaultPasswordPattern,
            PatternType = TriggerPatternType.Regex,
            Flags = TriggerFlags.OnLine | TriggerFlags.OnPrompt,
            Script = "#PW",
        });
        return cls;
    }

    /// <summary>The regex of the default name trigger.</summary>
    public const string DefaultNamePattern =
        @"(\bwhat\s+is\s+your\s+name|\bby\s+what\s+name|\bwhat\s+be\s+thy\s+name|\benter\s+(your\s+)?(character'?s?\s+|account\s+)?name|^\s*(user\s*name|login|account(\s+name)?|character(\s+name)?|name))[^:?>]{0,40}[:?>]\s*$";

    /// <summary>The regex of the default password trigger.</summary>
    public const string DefaultPasswordPattern = @"\bpass(word|phrase)\b[^:?>]{0,40}[:?>]\s*$";

    /// <summary>A trigger for a prompt: fires on prompts (GA/EOR or partial lines) and on lines.</summary>
    private static Trigger PromptTrigger(string pattern, string script) => new()
    {
        Pattern = pattern,
        Flags = TriggerFlags.OnLine | TriggerFlags.OnPrompt,
        Script = script,
    };

    /// <summary>
    /// A zMUD pattern matching the text literally from the start of the line: <c>What be thy name, adventurer? </c> becomes
    /// <c>^What be thy name, adventurer~?</c> (trailing spaces are dropped, wildcards and other special characters are
    /// escaped with <c>~</c>).
    /// </summary>
    public static string ToPattern(string promptText)
    {
        var text = promptText.TrimEnd();
        var sb = new StringBuilder(text.Length + 8).Append('^');
        foreach (var c in text)
        {
            if (PatternSpecials.Contains(c)) sb.Append('~');
            sb.Append(c);
        }
        return sb.ToString();
    }

    private const string PatternSpecials = "~*?%[]{}()&@$^|";

    [GeneratedRegex(@"#(ch(a(r(a(c(t(e(r)?)?)?)?)?)?)?|pw)\b|%(char|pass)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CredentialScript();
}
