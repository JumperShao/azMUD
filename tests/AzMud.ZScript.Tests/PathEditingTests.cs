using AzMud.Core.Mapping;
using AzMud.ZScript.Runtime;

namespace AzMud.ZScript.Tests;

/// <summary>The path editor's operations (cMUD's Expand, Collapse, Reverse, the trashcan and the direction buttons).</summary>
public class PathEditingTests
{
    private static readonly DirectionTable Stock = new();

    [Theory]
    [InlineData("3n2e", "nnnee")]
    [InlineData("2(open door)s", "(open door)(open door)s")]
    [InlineData("3n;open door;2e", "nnn;open door;ee")]
    [InlineData("", "")]
    public void Expand_writes_every_count_out(string path, string expected) => Assert.Equal(expected, Stock.ExpandCounts(path));

    [Theory]
    [InlineData("nnnee", "3n2e")]
    [InlineData("2nn(open)(open)s", "3n2(open)s")]
    [InlineData("nnn;open door;ee", "3n;open door;2e")]
    [InlineData("n e", "n e")]
    public void Collapse_counts_the_repeated_steps(string path, string expected) => Assert.Equal(expected, Stock.CollapseCounts(path));

    [Fact]
    public void Expand_and_collapse_walk_the_same_way()
    {
        const string path = "3n2(open door)hs";
        Assert.Equal(Stock.Expand(path), Stock.Expand(Stock.ExpandCounts(path)));
        Assert.Equal(path, Stock.CollapseCounts(Stock.ExpandCounts(path)));
    }

    [Theory]
    [InlineData("3n", 2, "2n", 2)]
    [InlineData("2n", 2, "n", 1)]
    [InlineData("3ne", 2, "2ne", 2)]
    [InlineData("3ne", 3, "3n", 2)]
    [InlineData("n(open door)", 12, "n", 1)]
    [InlineData("n;say hi", 8, "n;say h", 7)]
    [InlineData("n", 0, "n", 0)]
    public void The_trashcan_takes_one_step_off_before_the_caret(string path, int caret, string expected, int expectedCaret) =>
        Assert.Equal((expected, expectedCaret), Stock.DeleteStepBefore(path, caret));

    [Fact]
    public void The_direction_buttons_use_the_profiles_characters()
    {
        Assert.Equal("n", Stock.StepFor(Direction.North));
        Assert.Equal("h", Stock.StepFor(Direction.NorthWest)); // cMUD's English directions
        Assert.Equal("(in)", Stock.StepFor(Direction.In));
        Assert.Equal("l2s", Stock.Reverse("2nh"));
    }
}
