using System.Text;
using AzMud.Client;
using AzMud.Client.Net;
using AzMud.Client.Threading;
using AzMud.Core.Model;
using AzMud.Core.Text;
using AzMud.Lua;
using AzMud.ZScript;

namespace AzMud.App.Claude;

/// <summary>What happened in one step of a simulation.</summary>
public enum SimulationLineKind
{
    /// <summary>A line the (pretend) MUD sent.</summary>
    FromMud,
    /// <summary>What the user (pretend) typed.</summary>
    Typed,
    /// <summary>A line as it was shown in the virtual scrollback (after triggers: substitutions, colours, #ECHO, #SHOW...).</summary>
    Shown,
    /// <summary>A line shown in a named window (<c>#WIN</c>, <c>#CAPTURE</c>).</summary>
    Window,
    /// <summary>A command that would have been sent to the MUD (nothing was).</summary>
    Sent,
    /// <summary>azMUD's note (the setup, a limit reached).</summary>
    Note,
}

public sealed record SimulationLine(SimulationLineKind Kind, string Text, string? Colored = null);

/// <summary>A simulation: the steps given and what came of them, in order.</summary>
public sealed record SimulationResult(string Title, IReadOnlyList<SimulationLine> Lines)
{
    /// <summary>The result as Claude reads it.</summary>
    public string ToText(bool colors)
    {
        var sb = new StringBuilder();
        foreach (var line in Lines)
        {
            var text = colors && line.Colored is { } c ? c : line.Text;
            sb.AppendLine(line.Kind switch
            {
                SimulationLineKind.FromMud => "MUD>   " + text,
                SimulationLineKind.Typed => "TYPED> " + text,
                SimulationLineKind.Shown => "SHOWN: " + text,
                SimulationLineKind.Window => "WINDOW " + text,
                SimulationLineKind.Sent => "SENT>  " + text + "    (would be sent; nothing was)",
                _ => "NOTE:  " + text,
            });
        }
        return sb.ToString();
    }
}

/// <summary>One step of a simulation: a line from the MUD, a line the user types, or a pause.</summary>
public sealed record SimulationStep(string? FromMud = null, string? Typed = null, int WaitMs = 0);

/// <summary>
/// The sandbox Claude tests settings in (the <c>simulate</c> tool). Each run is a new, throwaway session: a copy of the
/// session's settings as edited in the package editor (drafts included) plus the settings being tested, with its own
/// zScript and Lua engines, on an <see cref="InMemoryTransport"/> instead of the network. The steps feed it lines "from the
/// MUD" and lines "typed"; what it shows (its virtual scrollback, after triggers ran) and what it would have sent to the
/// MUD (the transport's bytes, never sent anywhere) are the result. Nothing of it reaches the live session: the profile
/// is a deep copy (without the saved password or the character name, so no auto-login runs), its data folder is a
/// temporary folder deleted afterwards, the zScript engine's HTTP is refused, it has no user interface (no dialogs, no
/// programs started, no sounds) and no map.
/// </summary>
public sealed class ClaudeSimulator
{
    /// <summary>The longest a step waits for the session to go quiet.</summary>
    public static readonly TimeSpan StepTimeout = TimeSpan.FromSeconds(2);

    /// <summary>How long without output counts as quiet.</summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(120);

    /// <summary>The longest a whole simulation may take.</summary>
    public static readonly TimeSpan TotalTimeout = TimeSpan.FromSeconds(15);

    public const int MaxSteps = 60;

    public const int MaxLines = 400;

    private readonly Lazy<Profile> _base;
    private readonly string? _scriptsDirectory;
    private readonly string? _commonScriptsDirectory;
    private readonly string[] _secrets;

    /// <param name="baseProfile">A detached copy of the session's settings as edited (this class never changes it).</param>
    /// <param name="scriptsDirectory">The session's Lua <c>scripts/</c> folder (read only: Lua has no file writing).</param>
    /// <param name="secrets">Texts masked wherever they appear in the result (the session's saved password).</param>
    public ClaudeSimulator(Profile baseProfile, string? scriptsDirectory = null, IEnumerable<string?>? secrets = null,
        string? commonScriptsDirectory = null)
        : this(() => baseProfile, scriptsDirectory, secrets, commonScriptsDirectory)
    {
    }

    /// <param name="baseProfile">
    /// Makes the copy of the session's settings when the first simulation needs it (the app copies them on the UI thread,
    /// briefly; a turn without a simulation never pays for it).
    /// </param>
    public ClaudeSimulator(Func<Profile> baseProfile, string? scriptsDirectory = null, IEnumerable<string?>? secrets = null,
        string? commonScriptsDirectory = null)
    {
        _base = new Lazy<Profile>(baseProfile, LazyThreadSafetyMode.ExecutionAndPublication);
        _scriptsDirectory = scriptsDirectory;
        _commonScriptsDirectory = commonScriptsDirectory;
        _secrets = (secrets ?? []).Where(s => s is { Length: >= 3 }).Select(s => s!).ToArray();
    }

    private string Mask(string text)
    {
        foreach (var s in _secrets)
            if (text.Contains(s, StringComparison.Ordinal)) text = text.Replace(s, ScrollbackMasker.Mask, StringComparison.Ordinal);
        return text;
    }

    /// <summary>
    /// A copy of <paramref name="profile"/> fit for the sandbox: every setting deep-copied, the options and special
    /// characters copied, and no host, password, character or map.
    /// </summary>
    public static Profile CopyForSandbox(Profile profile)
    {
        var copy = new Profile
        {
            Name = profile.Name.EndsWith(" (simulation)", StringComparison.Ordinal) ? profile.Name : profile.Name + " (simulation)",
            Host = "simulation.invalid",
            Port = 1,
            Encoding = profile.Encoding,
            ColorCodes = new ColorCodeOptions { Enabled = profile.ColorCodes.Enabled, Prefix = profile.ColorCodes.Prefix, Codes = [.. profile.ColorCodes.Codes] },
            Syntax = new ScriptSyntaxOptions
            {
                CommandChar = profile.Syntax.CommandChar, SeparatorChar = profile.Syntax.SeparatorChar, VariableChar = profile.Syntax.VariableChar,
                SpeedwalkChar = profile.Syntax.SpeedwalkChar, VerbatimChar = profile.Syntax.VerbatimChar, QuoteChar = profile.Syntax.QuoteChar,
                EscapeChar = profile.Syntax.EscapeChar, ParamChar = profile.Syntax.ParamChar, FunctionChar = profile.Syntax.FunctionChar,
                DirectChar = profile.Syntax.DirectChar, SpeedwalkEnabled = profile.Syntax.SpeedwalkEnabled, ExpandVariables = profile.Syntax.ExpandVariables,
            },
        };
        foreach (var (key, value) in profile.Options) copy.Options[key] = value;
        foreach (var child in profile.Root.Children) copy.Root.Add(child.Clone(newIds: false));
        return copy;
    }

    /// <summary>
    /// Runs <paramref name="steps"/> with <paramref name="settings"/> (each with its class path) added to a copy of the
    /// base profile. Blocks the calling thread (the MCP server's) until done; never touches the UI thread.
    /// </summary>
    /// <param name="removed">Ids of the session's settings to take out first (the ones being changed or deleted).</param>
    public SimulationResult Run(IReadOnlyList<(SettingItem Item, string ClassPath)> settings, IReadOnlyList<SimulationStep> steps,
        IReadOnlyDictionary<string, string>? variables = null, string title = "Simulation", IReadOnlyCollection<string>? removed = null)
    {
        var lines = new List<SimulationLine>();
        var profile = CopyForSandbox(_base.Value);
        if (removed is { Count: > 0 })
            foreach (var old in profile.Root.Descendants().Where(i => removed.Contains(i.Id)).ToList())
                old.Parent?.Remove(old);
        foreach (var (item, classPath) in settings)
        {
            var folder = classPath.Length == 0 ? profile.Root : profile.Root.ResolveClass(classPath, create: true)!;
            folder.Add(item.Clone(newIds: true));
        }
        if (variables is not null)
            foreach (var (name, value) in variables)
                profile.GetOrCreateVariable(name.TrimStart('@')).Value = value;
        var changes = settings.Count + (removed?.Count(id => settings.All(s => s.Item.Id != id)) ?? 0);
        if (changes > 0) lines.Add(new SimulationLine(SimulationLineKind.Note, $"Testing {changes} proposed change{(changes == 1 ? "" : "s")} with the session's other settings."));

        var dataDirectory = Path.Combine(Path.GetTempPath(), "azmud-sim-" + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(dataDirectory);
        var transport = new InMemoryTransport();
        var gate = new object();
        var lastActivity = DateTime.UtcNow;
        void Touch()
        {
            lock (gate) lastActivity = DateTime.UtcNow;
        }
        void Add(SimulationLine line)
        {
            line = line with { Text = Mask(line.Text), Colored = line.Colored is null ? null : Mask(line.Colored) };
            lock (gate)
            {
                if (lines.Count < MaxLines) lines.Add(line);
                lastActivity = DateTime.UtcNow;
            }
        }
        var colorName = (Func<RgbColor, string?>)(c => ScrollbackMasker.ColorName(c, null));
        // Its own script thread: a step is done when the thread has caught up with it (Settle).
        var dispatcher = new ScriptThreadDispatcher("azMUD simulation");
        var session = new ClientSession(profile, dispatcher: dispatcher, transportFactory: () => transport);
        void Settle(DateTime deadline)
        {
            // Twice through the script thread (the connection posts what it reads), then until nothing more happens.
            for (var i = 0; i < 2; i++)
            {
                try { dispatcher.InvokeAsync(() => { }).Wait(StepTimeout); }
                catch (AggregateException) { }
                Thread.Sleep(20);
            }
            WaitQuiet(() => lastActivity, gate, deadline);
            // Everything the scripts queued is written to the transport (a slow machine's writer runs late).
            while (session.PendingWrites > 0 && DateTime.UtcNow < deadline) Thread.Sleep(5);
            // What the scripts sent reaches the transport through the connection's writer, after the script thread is
            // done: wait until the bytes written stop changing too (a slow machine is still writing when output is quiet).
            var written = transport.Written.Length;
            var stableSince = DateTime.UtcNow;
            while (DateTime.UtcNow < deadline && DateTime.UtcNow - stableSince < Quiet)
            {
                Thread.Sleep(15);
                var now = transport.Written.Length;
                if (now != written)
                {
                    written = now;
                    stableSince = DateTime.UtcNow;
                }
            }
        }
        ZScriptEngine? zscript = null;
        LuaScriptEngine? lua = null;
        try
        {
            zscript = new ZScriptEngine(new ZScriptOptions
            {
                DataDirectory = dataDirectory,
                GlobalsFile = Path.Combine(dataDirectory, "globals.ini"),
                HttpHandler = new RefusingHttpHandler(),
                ZMudLogicalOperators = ZScriptEngine.IsZMudCompatible(profile),
            });
            lua = new LuaScriptEngine(new LuaEngineOptions
            {
                ScriptsDirectory = _scriptsDirectory ?? dataDirectory,
                AdditionalScriptDirectories = _commonScriptsDirectory is { Length: > 0 } ? [_commonScriptsDirectory] : null,
            })
            {
                Bridge = new AzMud.App.Scripting.ZScriptBridge(zscript),
            };
            session.RegisterEngine(zscript);
            session.RegisterEngine(lua);
            session.LineAdded += (_, line) => Add(new SimulationLine(SimulationLineKind.Shown, line.Text, ScrollbackMasker.Colored(line, colorName)));
            session.WindowLineAdded += (_, e) => Add(new SimulationLine(SimulationLineKind.Window, $"[{e.Window}] {e.Line.Text}"));
            session.PromptUpdated += (_, _) => Touch();

            var deadline = DateTime.UtcNow + TotalTimeout;
            session.Connect(profile.Host, profile.Port);
            WaitUntil(() => session.IsConnected, StepTimeout);
            if (!session.IsConnected)
            {
                lines.Add(new SimulationLine(SimulationLineKind.Note, "The sandbox session did not start."));
                return new SimulationResult(title, lines);
            }
            Settle(deadline); // onConnect handlers
            var sentSoFar = 0;
            void CollectSent()
            {
                var written = transport.Written;
                if (written.Length <= sentSoFar) return;
                var chunk = written[sentSoFar..];
                sentSoFar = written.Length;
                foreach (var command in SentCommands(chunk, session.Encoding)) Add(new SimulationLine(SimulationLineKind.Sent, command));
            }
            CollectSent();

            foreach (var step in steps.Take(MaxSteps))
            {
                if (DateTime.UtcNow > deadline)
                {
                    lines.Add(new SimulationLine(SimulationLineKind.Note, $"Stopped: the simulation took longer than {TotalTimeout.TotalSeconds:0} s."));
                    break;
                }
                if (step.FromMud is { } fromMud)
                {
                    foreach (var text in fromMud.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
                    {
                        Add(new SimulationLine(SimulationLineKind.FromMud, text));
                        transport.ServerSend(session.Encoding.GetBytes(text + "\r\n"));
                    }
                }
                else if (step.Typed is { } typed)
                {
                    Add(new SimulationLine(SimulationLineKind.Typed, typed));
                    session.SubmitInput(typed);
                }
                if (step.WaitMs > 0) Thread.Sleep(Math.Clamp(step.WaitMs, 0, 5000));
                Settle(deadline);
                CollectSent();
            }
            if (steps.Count > MaxSteps) lines.Add(new SimulationLine(SimulationLineKind.Note, $"Only the first {MaxSteps} steps ran."));
            lock (gate)
                if (lines.Count >= MaxLines) lines.Add(new SimulationLine(SimulationLineKind.Note, $"Only the first {MaxLines} lines are kept."));
            return new SimulationResult(title, lines.ToList());
        }
        finally
        {
            try { session.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3)); }
            catch (AggregateException) { }
            dispatcher.Dispose();
            try { lua?.Dispose(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { }
            try { Directory.Delete(dataDirectory, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private static void WaitUntil(Func<bool> condition, TimeSpan timeout)
    {
        var end = DateTime.UtcNow + timeout;
        while (!condition() && DateTime.UtcNow < end) Thread.Sleep(10);
    }

    private static void WaitQuiet(Func<DateTime> lastActivity, object gate, DateTime deadline)
    {
        var start = DateTime.UtcNow;
        Thread.Sleep(Quiet / 2);
        while (DateTime.UtcNow < deadline && DateTime.UtcNow - start < StepTimeout)
        {
            DateTime last;
            lock (gate) last = lastActivity();
            if (DateTime.UtcNow - last >= Quiet && DateTime.UtcNow - start >= Quiet) return;
            Thread.Sleep(15);
        }
    }

    /// <summary>The command lines in bytes a client wrote: telnet negotiation left out, split at CR LF.</summary>
    public static IEnumerable<string> SentCommands(byte[] written, Encoding encoding)
    {
        var data = new List<byte>(written.Length);
        for (var i = 0; i < written.Length; i++)
        {
            var b = written[i];
            if (b != 255)
            {
                data.Add(b);
                continue;
            }
            if (i + 1 >= written.Length) break;
            var command = written[++i];
            if (command == 255) data.Add(255); // an escaped 255
            else if (command is >= 251 and <= 254) i++; // WILL/WONT/DO/DONT option
            else if (command == 250) // SB ... IAC SE
            {
                while (i + 1 < written.Length && !(written[i] == 255 && written[i + 1] == 240)) i++;
                i++;
            }
        }
        var text = encoding.GetString(data.ToArray());
        foreach (var line in text.Split('\n'))
        {
            var command = line.TrimEnd('\r');
            if (command.Length > 0) yield return command;
        }
    }

    private sealed class RefusingHttpHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("The simulation does not use the network.");
    }
}
