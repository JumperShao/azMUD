namespace AzMud.Import.Text;

/// <summary>What <see cref="ZMudSourceDetector"/> found: whether a text export is probably zMUD's, and why.</summary>
/// <param name="IsLikely">The text uses zMUD syntax that cMUD does not accept (offer the zMUD-source conversion by default).</param>
/// <param name="Evidence">The zMUD constructs found (the first sentence of each Compatibility Report message), at most five.</param>
/// <param name="Count">How many settings or statements showed zMUD syntax.</param>
public sealed record ZMudSourceDetection(bool IsLikely, IReadOnlyList<string> Evidence, int Count)
{
    /// <summary>Nothing found (not a text export, or no zMUD syntax).</summary>
    public static ZMudSourceDetection None { get; } = new(false, [], 0);
}

/// <summary>
/// Guesses whether a zScript text export was written for zMUD (so File › Import should convert it, as cMUD converts zMUD
/// settings) rather than cMUD. It reads the text as a zMUD source and counts the conversions that only zMUD syntax needs:
/// <c>@var = value</c>, <c>[expr]</c> and <c>&lt;@var&gt;</c> expansion, <c>%%1</c>, single <c>|</c>/<c>&amp;</c>
/// operators, the special aliases (<c>atconnect</c>...), <c>#GALIAS</c>/<c>#GVAR</c> and <c>#MENU</c> with a menu path.
/// Constructs both clients accept (Auto Append, class paths, <c>#FUNCTION</c>, <c>#GAG</c> in <c>#ONINPUT</c>, a
/// bare <c>#VAR</c> expression) are not evidence.
/// </summary>
public static class ZMudSourceDetector
{
    private static readonly string[] Ambiguous =
    [
        "Auto Append", "class specifiers", "#FUNC", "#GAG in a command input", "#VAR with", "#T+ created",
    ];

    /// <summary>Detects zMUD syntax in script text.</summary>
    public static ZMudSourceDetection Detect(string text)
    {
        SettingsImportResult result;
        try
        {
            result = ZScriptTextReader.Read(text, zmudSource: true);
        }
        catch (Exception ex) when (ex is SettingsImportException or FormatException or InvalidOperationException)
        {
            return ZMudSourceDetection.None;
        }
        if (result.CompatibilityReport is not { } report) return ZMudSourceDetection.None;
        var evidence = report.Issues
            .Where(i => i.Kind != CompatibilityIssueKind.Info && !Ambiguous.Any(a => i.Message.Contains(a, StringComparison.Ordinal)))
            .ToList();
        var reasons = evidence.Select(i => FirstSentence(i.Message)).ToList();
        // zMUD's global settings (KB 2632): cMUD removed the commands, so the text reader skips these definitions.
        var globals = System.Text.RegularExpressions.Regex.Matches(text, @"^\s*#(GALIAS|GVAR(IABLE)?)\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Multiline).Count;
        if (globals > 0) reasons.Add("#GALIAS and #GVAR define zMUD's global settings, which cMUD replaced with packages");
        var count = evidence.Count + globals;
        return new ZMudSourceDetection(count > 0, reasons.Distinct().Take(5).ToList(), count);
    }

    /// <summary>
    /// Detects zMUD syntax in a file when it is a zScript text export (<see cref="SettingsFormat.ZScriptText"/>); null
    /// for any other format (packages, XML, session folders), which the zMUD-source option does not apply to.
    /// </summary>
    public static ZMudSourceDetection? DetectFile(string path)
    {
        try
        {
            if (SettingsImporter.DetectFormat(path) != SettingsFormat.ZScriptText) return null;
            return Detect(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is SettingsImportException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Detects zMUD-only syntax in one setting's script (cMUD's Compatibility Report over a package): the constructs the
    /// zMUD-source conversion would change or flag (<c>@var = value</c>, <c>[expr]</c>, <c>&lt;@var&gt;</c>, <c>%%1</c>,
    /// single <c>|</c>/<c>&amp;</c>, <c>#GALIAS</c>/<c>#GVAR</c>, <c>#MENU</c> paths...), without changing anything.
    /// <paramref name="inputTrigger"/>: the script of a command-input (#ONINPUT) trigger.
    /// </summary>
    public static ZMudSourceDetection DetectScript(string script, bool inputTrigger = false)
    {
        if (string.IsNullOrWhiteSpace(script)) return ZMudSourceDetection.None;
        var issues = new List<(CompatibilityIssueKind Kind, string Message)>();
        try
        {
            new ZMudScriptConverter((kind, message) => issues.Add((kind, message))).ConvertScript(script, inputTrigger);
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or ArgumentException)
        {
            return ZMudSourceDetection.None;
        }
        var evidence = issues
            .Where(i => i.Kind != CompatibilityIssueKind.Info && !Ambiguous.Any(a => i.Message.Contains(a, StringComparison.Ordinal)))
            .Select(i => i.Message)
            .Distinct()
            .ToList();
        return new ZMudSourceDetection(evidence.Count > 0, evidence.Take(5).ToList(), evidence.Count);
    }

    /// <summary>
    /// The cMUD event a zMUD special alias name became (<c>atconnect</c> → <c>onConnect</c>, KB 2736), or null. cMUD no
    /// longer runs these aliases by themselves.
    /// </summary>
    public static string? SpecialAliasEvent(string aliasName) =>
        ZScriptTextReader.SpecialAliases.TryGetValue(aliasName.Trim(), out var e) ? e : null;

    private static string FirstSentence(string message)
    {
        var end = message.IndexOf("; ", StringComparison.Ordinal);
        var stop = message.IndexOf(". ", StringComparison.Ordinal);
        if (stop >= 0 && (end < 0 || stop < end)) end = stop;
        return (end > 0 ? message[..end] : message).TrimEnd('.');
    }
}
