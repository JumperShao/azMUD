using System.Text;
using AzMud.ZScript.Commands;
using AzMud.ZScript.Functions;

namespace AzMud.ZScript.Tests;

/// <summary>
/// Generates docs/status/zscript-coverage.md from the command and function tables and checks that the checked-in
/// file is current. Run with <c>AZMUD_UPDATE_COVERAGE=1</c> to rewrite it.
/// </summary>
public sealed class CoverageDocumentTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AzMud.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }

    private static string Status(ImplementationStatus s) => s switch
    {
        ImplementationStatus.Implemented => "implemented",
        ImplementationStatus.Partial => "partial",
        ImplementationStatus.NotApplicable => "n/a",
        _ => "missing",
    };

    private static string Escape(string? s) => (s ?? "").Replace("|", "\\|");

    internal static string Generate()
    {
        var commands = CommandTable.All.Where(c => !c.IsExtension).OrderBy(c => c.Name, StringComparer.Ordinal).ToList();
        var extensions = CommandTable.All.Where(c => c.IsExtension).ToList();
        var functions = FunctionTable.All.Where(f => !f.IsExtension).ToList();
        var funcExtensions = FunctionTable.All.Where(f => f.IsExtension).ToList();
        int Count<T>(IEnumerable<T> items, Func<T, ImplementationStatus> status, ImplementationStatus s) => items.Count(i => status(i) == s);

        var sb = new StringBuilder();
        sb.AppendLine("# zScript engine coverage (cMUD 3.34)");
        sb.AppendLine();
        sb.AppendLine("Generated from the command and function tables of `src/AzMud.ZScript` by `tests/AzMud.ZScript.Tests/CoverageDocumentTests.cs`");
        sb.AppendLine("(run the tests with `AZMUD_UPDATE_COVERAGE=1` to regenerate). Every documented command and function is listed; the");
        sb.AppendLine("lists come from cMUD's internal syntax table (`docs/reference/zscript-commands.md`, `docs/reference/zscript-functions.md`).");
        sb.AppendLine();
        sb.AppendLine("Status:");
        sb.AppendLine();
        sb.AppendLine("- **implemented**: behaves as documented.");
        sb.AppendLine("- **partial**: works, with the limitation given in the notes (usually a host feature that `IClientHost` does not expose).");
        sb.AppendLine("- **n/a**: cannot exist on a cross-platform client (the notes give the reason); parsed normally, running it reports");
        sb.AppendLine("  \"#XYZ is not supported on this platform: reason\" once and does nothing.");
        sb.AppendLine("- **missing**: parsed normally; running it reports \"#XYZ is not implemented yet\" once and does nothing.");
        sb.AppendLine();
        sb.AppendLine("| | Implemented | Partial | n/a | Missing | Total |");
        sb.AppendLine("|---|---:|---:|---:|---:|---:|");
        sb.AppendLine($"| Commands | {Count(commands, c => c.Status, ImplementationStatus.Implemented)} | {Count(commands, c => c.Status, ImplementationStatus.Partial)} | {Count(commands, c => c.Status, ImplementationStatus.NotApplicable)} | {Count(commands, c => c.Status, ImplementationStatus.Missing)} | {commands.Count} |");
        sb.AppendLine($"| Functions | {Count(functions, f => f.Status, ImplementationStatus.Implemented)} | {Count(functions, f => f.Status, ImplementationStatus.Partial)} | {Count(functions, f => f.Status, ImplementationStatus.NotApplicable)} | {Count(functions, f => f.Status, ImplementationStatus.Missing)} | {functions.Count} |");
        sb.AppendLine();
        sb.AppendLine("Language features (parser and interpreter) are covered by the tests in `tests/AzMud.ZScript.Tests`; see");
        sb.AppendLine("`src/AzMud.ZScript/README.md` for the design and the documented deviations from cMUD.");
        sb.AppendLine();

        sb.AppendLine("## Commands");
        sb.AppendLine();
        sb.AppendLine("| Command | Min. abbreviation | Status | Notes (limitation or n/a reason) |");
        sb.AppendLine("|---|---|---|---|");
        foreach (var c in commands)
            sb.AppendLine($"| #{c.Name} | #{c.MinAbbrev} | {Status(c.Status)} | {Escape(c.Note)} |");
        sb.AppendLine();
        sb.AppendLine("### azMUD command extensions");
        sb.AppendLine();
        sb.AppendLine("| Command | Notes |");
        sb.AppendLine("|---|---|");
        foreach (var c in extensions)
            sb.AppendLine($"| #{c.Name} | {c.Name switch { "ELSE" => "`#ELSE {cmds}` after an `#IF`", "ELSEIF" => "`#ELSEIF (cond) {cmds}` after an `#IF`", "GMCP" => "same as `#SENDGMCP`", "CLAUDE" => "`#CLAUDE [text]`: the Claude assistant's pane, with an optional message for Claude (azMUD's own)", "RELOADLUA" => "`#RELOADLUA [0|1]`: resets the Lua state (globals, require cache, Lua-made settings); re-runs onLoad unless 0", _ => "" }} |");
        foreach (var c in CommandTable.All.Where(c => c.Aliases.Count > 0))
            foreach (var alias in c.Aliases)
                sb.AppendLine($"| #{alias} | same as `#{c.Name}` (zMUD) |");
        sb.AppendLine();

        sb.AppendLine("## Functions");
        sb.AppendLine();
        sb.AppendLine("| Function | Status | Notes (limitation or n/a reason) |");
        sb.AppendLine("|---|---|---|");
        foreach (var f in functions)
            sb.AppendLine($"| %{f.Name} | {Status(f.Status)} | {Escape(f.Note)} |");
        sb.AppendLine();
        sb.AppendLine("### azMUD function extensions");
        sb.AppendLine();
        sb.AppendLine("| Function | Notes |");
        sb.AppendLine("|---|---|");
        foreach (var f in funcExtensions)
            sb.AppendLine($"| %{f.Name} | {Escape(f.Note)} |");
        sb.AppendLine("| %isdefined | same as `%defined` |");
        sb.AppendLine();

        sb.AppendLine("## Predefined variables");
        sb.AppendLine();
        sb.AppendLine("| Variable | Status | Notes |");
        sb.AppendLine("|---|---|---|");
        foreach (var (name, status, note) in Predefined)
            sb.AppendLine($"| %{name} | {status} | {note} |");
        return sb.ToString().Replace("\r\n", "\n");
    }

    private static readonly (string Name, string Status, string Note)[] Predefined =
    [
        ("1..%99, %0", "implemented", "trigger captures, alias/event/function arguments"),
        ("-1..%-99", "implemented", "the parsed arguments from n on, joined with single spaces (cMUD); the typed text when Parse arguments is off"),
        ("i, %repeatnum", "implemented", "innermost #LOOP/#FORALL/#REPEAT/#nnn counter; loops in calling scripts are visible"),
        ("j", "implemented", "the next outer loop counter (zMUD)"),
        ("key, %val", "implemented", "#LOOPDB"),
        ("cr, %lf, %crlf", "implemented", ""),
        ("char, %pass, %host, %port", "implemented", "from the profile"),
        ("class", "implemented", "the default class set by #CLASS"),
        ("context, %module", "implemented", "class / top-level class of the running setting"),
        ("line, %trigger", "implemented", "the triggering line"),
        ("line2, %line3", "implemented", "the lines received before the current one (IClientHost.RecentLines, local echoes skipped)"),
        ("lastcom, %lastcom2, %lastcom3", "implemented", "commands sent to the MUD"),
        ("lastinput, %lastin2", "implemented", "command lines processed"),
        ("secs", "implemented", "millisecond timer (since the engine started)"),
        ("ctime", "implemented", "seconds since the connection opened (IClientHost.ConnectedAt)"),
        ("version", "implemented", "334"),
        ("gmcp", "implemented", "`%gmcp.Package.Message.key` from IClientHost.GmcpData (merged by the session, case-insensitive); in GMCP triggers also `%gmcp.module`, `.package`, `.message`, `.data`, `.olddata`"),
        ("gmcp_errors", "implemented", "the raw text of GMCP messages that are not valid JSON, by package path"),
        ("param1..%param99, %t1..%t99", "implemented", "the trigger's captures; %t numbers the captures of every state of a multi-state trigger (ScriptContext.StateCaptures)"),
        ("x1..%x99", "implemented", "\"XStart XEnd\" of the captures (LineContext.GroupSpans)"),
        ("linecol", "implemented", "attribute of the first character (true colours are mapped to the nearest of the 16)"),
        ("window, %title, %names", "implemented", "the window name (#NAME, else the profile name); %names lists the open windows"),
        ("curwin", "implemented", "the window with the keyboard focus (IClientUi.ActiveWindow)"),
        ("windowid, %curwinid, %sessionnum", "implemented", "IClientUi.SessionNumber (1 without a UI)"),
        ("def", "implemented", "special characters"),
        ("null", "implemented", ""),
        ("rec", "implemented", "the current record of the database module (with its Num field, e.g. 20eq); an empty record when there is none"),
        ("mxp", "implemented", "the attributes of the MXP tag of the running MXP trigger"),
        ("mud", "implemented", "the MXP entities defined by the MUD (IClientHost.MxpEntities)"),
        ("selected, %selline, %selpos, %selword, %caption", "implemented", "from the IClientUi selection and menu state"),
        ("action", "implemented", "the script of the last trigger"),
        ("ip", "implemented", "the first IPv4 address of a network interface that is up"),
        ("tick, %ioresult", "implemented", "tick timer seconds left; result of the last file command"),
        ("zmap", "implemented", "always 0: the external zMapper plugin (legacy) is never loaded"),
        ("cmud, %session", "n/a", "the CMUDApplication/CMUDSession COM automation objects exist only on Windows"),
    ];

    [Fact]
    public void CoverageDocumentIsCurrent()
    {
        var path = Path.Combine(RepoRoot(), "docs", "status", "zscript-coverage.md");
        var generated = Generate();
        if (Environment.GetEnvironmentVariable("AZMUD_UPDATE_COVERAGE") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, generated);
        }
        Assert.True(File.Exists(path), "docs/status/zscript-coverage.md is missing; run the tests with AZMUD_UPDATE_COVERAGE=1");
        Assert.True(File.ReadAllText(path).Replace("\r\n", "\n") == generated,
            "docs/status/zscript-coverage.md is out of date; run the tests with AZMUD_UPDATE_COVERAGE=1");
    }

    [Fact]
    public void EveryDocumentedCommandAndFunctionIsListed()
    {
        Assert.Equal(250, CommandTable.All.Count(c => !c.IsExtension));
        Assert.Equal(231, FunctionTable.All.Count(f => !f.IsExtension));
    }
}
