using System.Text;

namespace AzMud.Import;

/// <summary>What a <see cref="CompatibilityIssue"/> says about a construct.</summary>
public enum CompatibilityIssueKind
{
    /// <summary>A zMUD construct was converted to its cMUD form.</summary>
    Converted,

    /// <summary>A construct that may behave differently in cMUD (and azMUD); it was left as it is.</summary>
    Warning,

    /// <summary>Background information (a zMUD feature that cMUD handles differently, but that needs no change).</summary>
    Info,
}

/// <summary>One entry of a <see cref="CompatibilityReport"/>.</summary>
/// <param name="Kind">Converted, a possible difference, or information.</param>
/// <param name="Setting">The setting concerned, e.g. <c>alias "k"</c> or <c>trigger "^You are hungry" (Food)</c>.</param>
/// <param name="Message">What was converted, or what may behave differently and how to fix it.</param>
/// <param name="Location">Where the setting is in the source (<c>line 12</c>), if known.</param>
public sealed record CompatibilityIssue(CompatibilityIssueKind Kind, string Setting, string Message, string? Location = null)
{
    /// <inheritdoc />
    public override string ToString() =>
        (Location is null ? "" : Location + ": ") + Setting + ": " + Message;
}

/// <summary>
/// The Compatibility Report of a zMUD-source import (cMUD's report, KB 2786: "scans all scripts ... and flags various
/// other common mistakes ... Most of the Changes from zMUD are flagged"): what was converted to cMUD syntax and what
/// may still behave differently. <see cref="ToText"/> is the text the App shows (and can save).
/// </summary>
public sealed class CompatibilityReport
{
    private readonly List<CompatibilityIssue> _issues = new();

    /// <summary>The issues, in source order.</summary>
    public IReadOnlyList<CompatibilityIssue> Issues => _issues;

    /// <summary>The source file, if known.</summary>
    public string? SourcePath { get; init; }

    /// <summary>Constructs converted to cMUD syntax.</summary>
    public IEnumerable<CompatibilityIssue> Converted => _issues.Where(i => i.Kind == CompatibilityIssueKind.Converted);

    /// <summary>Constructs that may behave differently.</summary>
    public IEnumerable<CompatibilityIssue> Warnings => _issues.Where(i => i.Kind == CompatibilityIssueKind.Warning);

    /// <summary>True when nothing was converted or flagged.</summary>
    public bool IsEmpty => _issues.Count == 0;

    internal void Add(CompatibilityIssue issue) => _issues.Add(issue);

    /// <summary>The report as text: the constructs that may behave differently first, then the conversions, then notes.</summary>
    public string ToText()
    {
        var sb = new StringBuilder();
        sb.Append("Compatibility Report");
        if (SourcePath is not null) sb.Append(" for ").Append(Path.GetFileName(SourcePath));
        sb.AppendLine();
        sb.AppendLine("zMUD scripts converted to cMUD syntax. The report is not perfect: it may flag scripts that work, and miss some that do not.");
        if (IsEmpty)
        {
            sb.AppendLine();
            sb.AppendLine("No zMUD-specific constructs were found.");
            return sb.ToString();
        }
        Section(sb, "May behave differently", CompatibilityIssueKind.Warning);
        Section(sb, "Converted", CompatibilityIssueKind.Converted);
        Section(sb, "Notes", CompatibilityIssueKind.Info);
        return sb.ToString();
    }

    private void Section(StringBuilder sb, string title, CompatibilityIssueKind kind)
    {
        var items = _issues.Where(i => i.Kind == kind).ToList();
        if (items.Count == 0) return;
        sb.AppendLine();
        sb.Append(title).Append(" (").Append(items.Count).AppendLine(")");
        foreach (var i in items) sb.Append("  ").AppendLine(i.ToString());
    }
}
