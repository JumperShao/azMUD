using AzMud.App.Controls;
using AzMud.App.Tests.Support;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless.XUnit;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>
/// Claude's replies as Markdown (<see cref="MarkdownParser"/>, <see cref="MarkdownView"/>): inline code without its
/// backticks, fenced code blocks with their language and a Copy button, bold, italic, lists, headings, links, quotes and
/// tables, all selectable.
/// </summary>
public class MarkdownTests
{
    private static string Plain(IReadOnlyList<MdInline> inlines) => MarkdownParser.PlainText(inlines);

    [Fact]
    public void Inline_code_bold_italic_strike_and_links()
    {
        var p = Assert.IsType<MdParagraph>(Assert.Single(MarkdownParser.Parse("Type `#ALIAS eb {eat bread}` then **save** it, *now* ~~or never~~ — see [the docs](https://example.com/a)")));
        Assert.Equal("Type #ALIAS eb {eat bread} then save it, now or never — see the docs", Plain(p.Inlines));
        Assert.Equal("#ALIAS eb {eat bread}", Assert.IsType<MdCode>(p.Inlines[1]).Code);
        Assert.Equal("save", Plain(Assert.IsType<MdStrong>(p.Inlines[3]).Children));
        Assert.Equal("now", Plain(Assert.IsType<MdEmphasis>(p.Inlines[5]).Children));
        Assert.IsType<MdStrike>(p.Inlines[7]);
        var link = Assert.IsType<MdLink>(p.Inlines[^1]);
        Assert.Equal("https://example.com/a", link.Url);

        // Double backticks hold a backtick; nesting; snake_case is not emphasis; unclosed markers stay text; escapes.
        Assert.Equal("a `b` c", Assert.IsType<MdCode>(Assert.Single(MarkdownParser.ParseInlines("`` a `b` c ``"))).Code);
        var nested = Assert.IsType<MdStrong>(Assert.Single(MarkdownParser.ParseInlines("**bold *and italic***")));
        Assert.Contains(nested.Children, c => c is MdEmphasis);
        Assert.Equal("my_var_name", Plain(MarkdownParser.ParseInlines("my_var_name")));
        Assert.Equal("2 * 3 and a ` tick", Plain(MarkdownParser.ParseInlines("2 * 3 and a ` tick")));
        Assert.Equal("*not italic*", Plain(MarkdownParser.ParseInlines(@"\*not italic\*")));
        Assert.Equal("https://x.org", Assert.IsType<MdLink>(Assert.Single(MarkdownParser.ParseInlines("<https://x.org>"))).Url);
        // __bold__ and _italic_ too.
        Assert.IsType<MdStrong>(Assert.Single(MarkdownParser.ParseInlines("__b__")));
        Assert.IsType<MdEmphasis>(Assert.Single(MarkdownParser.ParseInlines("_i_")));
    }

    [Fact]
    public void Fenced_code_blocks_keep_their_text_and_language()
    {
        var blocks = MarkdownParser.Parse("Here:\n\n```zscript\n#TRIGGER {^You are hungry} {eb}\n  #ECHO **not bold**\n```\nDone.");
        Assert.Equal(3, blocks.Count);
        var code = Assert.IsType<MdCodeBlock>(blocks[1]);
        Assert.Equal("zscript", code.Language);
        Assert.Equal("#TRIGGER {^You are hungry} {eb}\n  #ECHO **not bold**", code.Code);
        // Tildes, no language, and a fence never closed (the rest is code).
        Assert.Equal(("", "a\nb"), (Assert.IsType<MdCodeBlock>(Assert.Single(MarkdownParser.Parse("~~~\na\nb\n~~~"))) is var t ? (t.Language, t.Code) : default));
        Assert.Equal("x\ny", Assert.IsType<MdCodeBlock>(Assert.Single(MarkdownParser.Parse("```lua\nx\ny"))).Code);
    }

    [Fact]
    public void Headings_lists_quotes_rules_and_tables()
    {
        var blocks = MarkdownParser.Parse("""
            ## What I changed
            1. The trigger
            2. The alias, with:
               - `eb`
               - `dr`
            3. Nothing else

            - one
            - two
              still two

            > a quote

            ---

            | Setting | Kind |
            |---|:--|
            | `eb` | alias |
            | hunger | trigger |
            """);
        Assert.Equal((2, "What I changed"), Assert.IsType<MdHeading>(blocks[0]) is var h ? (h.Level, Plain(h.Inlines)) : default);
        var ordered = Assert.IsType<MdList>(blocks[1]);
        Assert.Equal(1, ordered.Start);
        Assert.Equal(3, ordered.Items.Count);
        var inner = Assert.IsType<MdList>(Assert.Single(ordered.Items[1].Children));
        Assert.Null(inner.Start);
        Assert.Equal(["eb", "dr"], inner.Items.Select(i => Plain(i.Inlines)));
        var bullets = Assert.IsType<MdList>(blocks[2]);
        Assert.Equal(["one", "two still two"], bullets.Items.Select(i => Plain(i.Inlines)));
        Assert.Equal("a quote", Plain(Assert.IsType<MdParagraph>(Assert.Single(Assert.IsType<MdQuote>(blocks[3]).Blocks)).Inlines));
        Assert.IsType<MdRule>(blocks[4]);
        var table = Assert.IsType<MdTable>(blocks[5]);
        Assert.Equal(["Setting", "Kind"], table.Header.Select(Plain));
        Assert.Equal(2, table.Rows.Count);
        Assert.IsType<MdCode>(Assert.Single(table.Rows[0][0]));
    }

    [AvaloniaFact]
    public async Task The_view_shows_no_Markdown_syntax_and_its_code_blocks_can_be_copied()
    {
        var view = new MarkdownView { Markdown = "Use `eb` to **eat**.\n\n```zscript\neat bread\n```\n\n- [docs](https://example.com)" };
        var window = new Window { Content = view, Width = 500, Height = 400 };
        window.Show();
        Ui.Drain();
        var texts = view.GetVisualDescendants().OfType<SelectableTextBlock>().ToList();
        var all = string.Join("\n", texts.Select(t => t.Inlines is { Count: > 0 } i ? string.Concat(i.OfType<Run>().Select(r => r.Text)) : t.Text));
        Assert.DoesNotContain("`", all);
        Assert.DoesNotContain("**", all);
        Assert.DoesNotContain("](", all);
        Assert.Contains("Use eb to eat.", all);
        // Inline code: the monospaced font on a background.
        var code = texts[0].Inlines!.OfType<Run>().Single(r => r.Text == "eb");
        Assert.NotNull(code.Background);
        Assert.Equal(FontWeight.Bold, texts[0].Inlines!.OfType<Run>().Single(r => r.Text == "eat").FontWeight);
        // The code block: its language, its text, and Copy.
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "zscript");
        Assert.Contains(texts, t => t.Text == "eat bread");
        var copy = view.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("mdCopy"));
        copy.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Ui.WaitUntil(() => window.Clipboard!.TryGetTextAsync().GetAwaiter().GetResult() == "eat bread", what: "the code copied");
        // The link is underlined text with its address (a click opens it).
        var link = view.GetVisualDescendants().OfType<MarkdownTextBlock>().Single(t => t.Links.Count == 1);
        Assert.Equal("https://example.com", link.Links[0].Url);
        window.Close();
    }
}
