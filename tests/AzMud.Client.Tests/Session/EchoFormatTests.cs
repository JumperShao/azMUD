using AzMud.Client;
using AzMud.Core.Text;

namespace AzMud.Client.Tests.Session;

public class EchoFormatTests
{
    private static readonly TextStyle Base = new(RgbColor.FromHex("#C0C000"), RgbColor.Default);

    private static StyledLine Render(string template, string command = "look", string time = "12:34:56",
        Func<string, string?>? resolve = null) =>
        EchoFormat.Render(template, command, new DateTime(2026, 12, 3, 12, 34, 56), Base, _ => time, resolve)!;

    private static string? ResolveEcho(string token) => token switch
    {
        "%char" => "Zugg",
        "%host" => "mud.example.org",
        "@hp" => "42",
        "@rec.key" => "value",
        "%missing" or "@missing" => null,
        _ => null,
    };

    [Fact]
    public void Blank_template_returns_null()
    {
        Assert.Null(EchoFormat.Render("", "look", DateTime.Now, Base, _ => ""));
        Assert.Null(EchoFormat.Render("   ", "look", DateTime.Now, Base, _ => ""));
        Assert.Null(EchoFormat.Render(null, "look", DateTime.Now, Base, _ => ""));
    }

    [Fact]
    public void Placeholders_are_replaced()
    {
        var line = Render("%command [%time] %% %COMMAND", "north", "01:02:03");
        Assert.Equal("north [01:02:03] % north", line.Text);
    }

    [Fact]
    public void Unknown_placeholder_is_kept_as_text()
    {
        Assert.Equal("look %foo", Render("%command %foo").Text);
    }

    [Fact]
    public void Predefined_and_user_variables_are_resolved()
    {
        var line = Render("%char@%host %command @hp [%time]", "north", resolve: ResolveEcho);
        Assert.Equal("Zugg@mud.example.org north 42 [12:34:56]", line.Text);
    }

    [Fact]
    public void Variables_with_dots_are_one_token()
    {
        Assert.Equal("value", Render("@rec.key", resolve: ResolveEcho).Text);
    }

    [Fact]
    public void Missing_variables_become_empty_without_a_resolver_they_stay_literal()
    {
        Assert.Equal("look []", Render("%command [%missing]", resolve: ResolveEcho).Text);
        Assert.Equal("look [ ]", Render("%command [%missing @missing]", resolve: ResolveEcho).Text); // both empty, the space stays
        Assert.Equal("%char @hp", Render("%char @hp").Text); // no resolver: untouched
    }

    [Fact]
    public void Resolved_variable_values_are_not_parsed_as_tags()
    {
        Assert.Equal("<red>", Render("%char", resolve: _ => "<red>").Text);
        Assert.Equal("<red> look", Render("%char %command", resolve: _ => "<red>").Text);
    }

    private static TextStyle StyleOf(StyledLine line, string text)
    {
        var at = line.Text.IndexOf(text, StringComparison.Ordinal);
        Assert.True(at >= 0, $"'{text}' not in '{line.Text}'");
        return line.StyleAt(at);
    }

    [Fact]
    public void Colour_tags_style_the_text_that_follows_and_reset_restores_base()
    {
        var line = Render("<cyan>></> %command <gray>[%time]</>");
        Assert.Equal("> look [12:34:56]", line.Text);
        Assert.Equal(RgbColor.FromHex("#008080"), StyleOf(line, ">").Foreground);
        Assert.Equal(Base, StyleOf(line, "look"));
        Assert.Equal(RgbColor.FromHex("#C0C0C0"), StyleOf(line, "[12:34:56]").Foreground);
    }

    [Fact]
    public void Hex_and_bright_and_attribute_tags_work()
    {
        var line = Render("<#123456,b><b>hi</> <high,red>x</> <on blue>y</>");
        Assert.Equal("hi x y", line.Text);
        var hi = StyleOf(line, "hi");
        Assert.Equal(RgbColor.FromHex("#123456"), hi.Foreground);
        Assert.True(hi.Attributes.HasFlag(TextAttributes.Bold));
        Assert.Equal(RgbColor.FromHex("#FF0000"), StyleOf(line, "x").Foreground);
        Assert.Equal(RgbColor.FromHex("#000080"), StyleOf(line, "y").Background);
    }

    [Fact]
    public void Unrecognised_tags_are_kept_literally()
    {
        Assert.Equal("<blink>look", Render("<blink>%command").Text);
        Assert.Equal("a < b look", Render("a < b %command").Text); // unclosed '<' kept, placeholder still replaced
    }

    [Fact]
    public void A_command_containing_angle_brackets_is_not_parsed_as_tags()
    {
        // Only the template is scanned; %command is inserted verbatim.
        var line = Render("%command", "<red>not a tag");
        Assert.Equal("<red>not a tag", line.Text);
        Assert.Equal(Base, line.Runs[0].Style);
    }
}
