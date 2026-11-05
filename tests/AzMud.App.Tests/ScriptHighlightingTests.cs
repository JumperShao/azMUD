using AzMud.App.Controls;
using AzMud.Core.Model;
using Avalonia.Headless.XUnit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Highlighting;

namespace AzMud.App.Tests;

/// <summary>The zScript highlighting rules (Assets/Highlighting/ZScript.xshd).</summary>
public class ScriptHighlightingTests
{
    private static string ColorAt(string text, string part, int occurrence = 0)
    {
        var doc = new TextDocument(text);
        var highlighter = new DocumentHighlighter(doc, ScriptHighlighting.For(ScriptLanguage.ZScript)!);
        var line = highlighter.HighlightLine(1);
        var at = -1;
        for (var i = 0; i <= occurrence; i++) at = text.IndexOf(part, at + 1, StringComparison.Ordinal);
        var section = line.Sections.LastOrDefault(s => s.Offset <= at && at < s.Offset + s.Length);
        return section?.Color.Name ?? "";
    }

    [AvaloniaFact]
    public void A_brace_after_a_variable_is_a_brace_and_indirect_variables_keep_theirs()
    {
        const string text = "#raiseevent onMove {@MovementData.LastRoom} {%roomkey} @{name}";
        Assert.Equal("Variable", ColorAt(text, "@MovementData"));
        Assert.Equal("Brace", ColorAt(text, "}"));
        Assert.Equal("Function", ColorAt(text, "%roomkey"));
        Assert.Equal("Brace", ColorAt(text, "}", 1));
        Assert.Equal("Variable", ColorAt(text, "}", 2)); // @{name}
    }
}
