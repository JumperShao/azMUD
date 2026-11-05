using AzMud.Client.Ansi;
using AzMud.Core.Text;

namespace AzMud.Client.Tests.Ansi;

public class AnsiEncoderTests
{
    private static readonly AnsiPalette P = AnsiPalette.ZMud;
    private readonly AnsiEncoder _encoder = new();

    private static StyledLine Parse(string text) => AnsiParser.ParseLines(text).Single();

    [Theory]
    [InlineData("plain")]
    [InlineData("\x1B[1;31mHello\x1B[0m world")]
    [InlineData("\x1B[32mgreen\x1B[0m")]
    [InlineData("a\x1B[4mb\x1B[0m")]
    [InlineData("\x1B[1;33;44mX\x1B[0m")]
    [InlineData("\x1B[91mbright\x1B[0m")]
    [InlineData("\x1B[38;5;208morange\x1B[0m")]
    [InlineData("\x1B[38;2;1;2;3mrgb\x1B[0m")]
    [InlineData("\x1B[31mred\x1B[1mbright\x1B[0m")]
    public void Typical_mud_output_round_trips(string ansi)
    {
        Assert.Equal(ansi, _encoder.Encode(Parse(ansi)));
    }

    [Fact]
    public void Any_parsed_line_reparses_to_the_same_styles()
    {
        var inputs = new[]
        {
            "\x1B[1;31ma\x1B[22mb\x1B[0;4;7mc\x1B[24;38;5;1md\x1B[1me\x1B[0mf",
            "\x1B[44;1;37mX\x1B[49mY\x1B[39mZ",
            "\x1B[3;9;2mq\x1B[23mr\x1B[48;2;9;9;9ms",
        };
        foreach (var input in inputs)
        {
            var line = Parse(input);
            var again = Parse(_encoder.Encode(line));
            Assert.Equal(line.Runs.Select(r => (r.Text, r.Style)), again.Runs.Select(r => (r.Text, r.Style)));
        }
    }

    [Fact]
    public void Dark_colour_with_bold_uses_256_form()
    {
        var line = new StyledLine();
        line.Append("x", new TextStyle(P[1], RgbColor.Default, TextAttributes.Bold));
        Assert.Equal("\x1B[1;38;5;1mx\x1B[0m", _encoder.Encode(line));
    }

    [Fact]
    public void Without_bold_as_bright_bright_colours_use_9x_codes()
    {
        var encoder = new AnsiEncoder(P, boldAsBright: false);
        var line = new StyledLine();
        line.Append("x", new TextStyle(P[9], RgbColor.Default, TextAttributes.Bold));
        Assert.Equal("\x1B[1;91mx\x1B[0m", encoder.Encode(line));
    }

    [Fact]
    public void Reset_at_end_is_optional()
    {
        var line = Parse("\x1B[31mred");
        Assert.Equal("\x1B[31mred", new AnsiEncoder { ResetAtEnd = false }.Encode(line));
    }

    [Fact]
    public void Index_map_points_back_to_plain_text()
    {
        var line = Parse("ab\x1B[31mcd\x1B[0me");
        var encoded = _encoder.Encode(line, out var map);
        Assert.Equal("ab\x1B[31mcd\x1B[0me", encoded);
        Assert.Equal(encoded.Length + 1, map.Length);
        Assert.Equal(2, map[encoded.IndexOf('c')]);
        Assert.Equal(2, map[2]);                 // escape characters map to the next text character
        Assert.Equal(4, map[encoded.IndexOf('e')]);
        Assert.Equal(5, map[^1]);
    }

    [Fact]
    public void Links_are_emitted_as_osc8_when_requested()
    {
        var line = new StyledLine();
        line.Append("go", TextStyle.Default with { Link = "http://x" });
        line.Append("!", TextStyle.Default);
        Assert.Equal("\x1B]8;;http://x\x1B\\go\x1B]8;;\x1B\\!", new AnsiEncoder { IncludeLinks = true }.Encode(line));
        Assert.Equal("go!", _encoder.Encode(line));
    }

    [Fact]
    public void Transition_helper()
    {
        var red = new TextStyle(P[1], RgbColor.Default);
        Assert.Equal("\x1B[31m", _encoder.Transition(TextStyle.Default, red));
        Assert.Equal("\x1B[0m", _encoder.Transition(red, TextStyle.Default));
        Assert.Equal("", _encoder.Transition(red, red));
    }
}
