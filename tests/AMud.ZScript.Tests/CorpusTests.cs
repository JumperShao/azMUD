using System.Text;
using AMud.Core.Model;
using AMud.Core.Scripting;
using AMud.ZScript.Syntax;
using Microsoft.Data.Sqlite;
using Xunit.Abstractions;

namespace AMud.ZScript.Tests;

/// <summary>A fact that is skipped when the local-only cMUD sample packages are not present.</summary>
public sealed class CorpusFactAttribute : FactAttribute
{
    public CorpusFactAttribute()
    {
        if (Corpus.Packages.Count == 0) Skip = "The cMUD sample packages (references/Packages, references/aardwolf) are not available.";
    }
}

/// <summary>Scripts and patterns extracted from the real cMUD packages under references/ (never copied into the repo).</summary>
public static class Corpus
{
    public sealed record Item(string Package, long Id, int Kind, string Name, string Script, bool IsRegex, int Options);

    private static readonly Lazy<List<string>> _packages = new(FindPackages);
    private static readonly Lazy<List<Item>> _items = new(Load);

    public static IReadOnlyList<string> Packages => _packages.Value;

    public static IReadOnlyList<Item> Items => _items.Value;

    private static List<string> FindPackages()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AMud.slnx"))) dir = dir.Parent;
        if (dir is null) return [];
        var result = new List<string>();
        foreach (var sub in new[] { "references/Packages", "references/aardwolf" })
        {
            var path = Path.Combine(dir.FullName, sub);
            if (!Directory.Exists(path)) continue;
            foreach (var file in Directory.GetFiles(path, "*.pkg"))
            {
                // Only SQLite 3 files (the *_bak.pkg of cMUD 2 are SQLite 2).
                var header = new byte[15];
                using (var fs = File.OpenRead(file))
                    if (fs.Read(header, 0, header.Length) != header.Length) continue;
                if (Encoding.ASCII.GetString(header) == "SQLite format 3") result.Add(file);
            }
        }
        return result;
    }

    private static List<Item> Load()
    {
        var items = new List<Item>();
        foreach (var file in Packages)
        {
            using var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT id, kind, name, val, opt FROM settings ORDER BY id";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var kind = Convert.ToInt32(r.GetValue(1) is DBNull or "" ? 0 : r.GetValue(1));
                var opt = r.GetValue(4) is long o ? (int)o : 0;
                items.Add(new Item(Path.GetFileName(file), r.GetInt64(0), kind, r.IsDBNull(2) ? "" : r.GetString(2),
                    r.IsDBNull(3) ? "" : r.GetString(3).Replace("\r\n", "\n"), (opt & 64) != 0, opt));
            }
        }
        return items;
    }

    /// <summary>Setting kinds whose <c>val</c> column is a script (module, class, alias, trigger, macro, button, event, function).</summary>
    public static bool IsScriptKind(int kind) => kind is 0 or 1 or 2 or 5 or 6 or 7 or 12 or 13;
}

public sealed class CorpusTests(ITestOutputHelper output) : ScriptTestBase
{
    [CorpusFact]
    public void AllPackageScriptsParseWithoutErrors()
    {
        var scripts = Corpus.Items.Where(i => Corpus.IsScriptKind(i.Kind) && i.Script.Trim().Length > 0).ToList();
        var failures = new List<string>();
        var warnings = new List<string>();
        foreach (var item in scripts)
        {
            var parsed = ScriptParser.Parse(item.Script);
            foreach (var d in parsed.Diagnostics)
            {
                var text = $"{item.Package} #{item.Id} (kind {item.Kind}, {item.Name}): {d}";
                if (d.Severity == DiagnosticSeverity.Error) failures.Add(text);
                else warnings.Add(text);
            }
        }
        output.WriteLine($"{Corpus.Packages.Count} packages, {scripts.Count} scripts, {failures.Count} errors, {warnings.Count} warnings");
        foreach (var w in warnings) output.WriteLine("warning: " + w);
        Assert.True(failures.Count == 0, string.Join("\n", failures));
        Assert.NotEmpty(scripts);
    }

    [CorpusFact]
    public void AllTriggerPatternsCompile()
    {
        var triggers = Corpus.Items.Where(i => i.Kind == 5).ToList();
        var failures = new List<string>();
        foreach (var t in triggers)
        {
            try
            {
                var regex = Engine.Compile(t.Name, t.IsRegex ? TriggerPatternType.Regex : TriggerPatternType.ZMud, caseSensitive: false);
                output.WriteLine($"{t.Package} #{t.Id} {(t.IsRegex ? "regex" : "zmud")} {{{t.Name}}} => {regex}");
            }
            catch (ArgumentException ex)
            {
                failures.Add($"{t.Package} #{t.Id} {{{t.Name}}}: {ex.Message}");
            }
        }
        output.WriteLine($"{triggers.Count} trigger patterns, {failures.Count} failures");
        Assert.True(failures.Count == 0, string.Join("\n", failures));
        Assert.NotEmpty(triggers);
    }

    [CorpusFact]
    public void AllPackageScriptsRunWithoutInternalErrors()
    {
        // Load the variables of every package so that scripts see realistic data, then run every script with dummy arguments.
        foreach (var v in Corpus.Items.Where(i => i.Kind == 3))
            Profile.Root.Add(new Variable { Name = v.Name, Value = v.Script });
        var scripts = Corpus.Items.Where(i => Corpus.IsScriptKind(i.Kind) && i.Script.Trim().Length > 0).ToList();
        foreach (var item in scripts)
        {
            var context = new ScriptContext
            {
                Args = ["whole line", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12", "13", "14", "15", "16"],
                Named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["channel"] = "gtell", ["text"] = "hello", ["roomName"] = "A room", ["exits"] = "NSEW", ["enemyName"] = "orc",
                    ["spellNo"] = "12", ["duration"] = "30", ["roomKey"] = "11903", ["showPage"] = "1",
                },
            };
            Engine.Execute(item.Script, context);
            Host.AdvanceMs(100_000);
        }
        var internalErrors = Host.Errors.Where(e => e.Contains("script error", StringComparison.OrdinalIgnoreCase) || e.Contains("syntax", StringComparison.OrdinalIgnoreCase)).ToList();
        output.WriteLine($"{scripts.Count} scripts run; {Host.Sent.Count} commands sent; {Host.Errors.Count} messages");
        foreach (var e in Host.Errors.Distinct()) output.WriteLine("message: " + e);
        Assert.True(internalErrors.Count == 0, string.Join("\n", internalErrors));
    }

    [CorpusFact]
    public void CommandUsageInCorpus()
    {
        // Frequency of #commands and %functions in the sample packages (used to prioritise the implementation).
        var commands = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var functions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in Corpus.Items.Where(i => Corpus.IsScriptKind(i.Kind)))
        {
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(item.Script, @"#([a-zA-Z]+[+-]?)"))
            {
                var cmd = Commands.CommandTable.Resolve(m.Groups[1].Value);
                if (cmd is not null) commands[cmd.Name] = commands.GetValueOrDefault(cmd.Name) + 1;
            }
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(item.Script, @"%([a-zA-Z]+)\("))
                functions[m.Groups[1].Value.ToLowerInvariant()] = functions.GetValueOrDefault(m.Groups[1].Value.ToLowerInvariant()) + 1;
        }
        foreach (var (name, count) in commands.OrderByDescending(kv => kv.Value))
        {
            var info = Commands.CommandTable.Get(name);
            output.WriteLine($"#{name}: {count} ({info.Status})");
            Assert.True(info.IsImplemented, $"#{name} is used by the sample packages but not implemented");
        }
        foreach (var (name, count) in functions.OrderByDescending(kv => kv.Value))
        {
            var info = Functions.FunctionTable.Find(name);
            output.WriteLine($"%{name}: {count} ({info?.Status})");
            Assert.True(info?.IsImplemented == true, $"%{name} is used by the sample packages but not implemented");
        }
    }
}
