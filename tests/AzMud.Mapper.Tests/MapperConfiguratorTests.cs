using AzMud.Core.Text;
using AzMud.Mapper.Services;
using AzMud.Mapper.Tracking;
using Role = AzMud.Mapper.Services.ConfigLineRole;

namespace AzMud.Mapper.Tests;

/// <summary>
/// The configuration wizard's logic (cMUD's Auto Configuration): proposing the room's lines, deriving the text capture
/// settings from the marking, and checking them with the capture itself.
/// </summary>
public sealed class MapperConfiguratorTests
{
    private static readonly RgbColor Cyan = new(0, 255, 255);

    /// <summary>An Aardwolf-like room: a coloured name, an indented description, a blank line, the exits, a mob, the GA prompt.</summary>
    private static List<ConfigLine> Aardwolf() =>
    [
        new("You walk south."),
        new("The Aylor Grand Bazaar (G)", Cyan),
        new("   Merchants from every corner of the realm crowd this square, shouting"),
        new("their prices over the din of the crowd."),
        new(""),
        new("[ Exits: north east south west ]"),
        new("A town crier is here, shouting the news."),
        new("[ 1000/1000hp 500/500mn 800/800mv 0qt 1234tnl ] >", IsPrompt: true),
    ];

    [Fact]
    public void An_Aardwolf_like_room_is_proposed_by_its_name_colour_the_exit_keyword_and_the_prompt()
    {
        var lines = Aardwolf();
        var roles = MapperConfigurator.Propose(lines);
        Assert.Equal([Role.None, Role.Name, Role.Description, Role.Description, Role.None, Role.Exits, Role.None, Role.Prompt], roles);
    }

    [Fact]
    public void The_settings_derived_for_it_find_the_room_as_marked()
    {
        var lines = Aardwolf();
        var roles = MapperConfigurator.Propose(lines);
        var settings = MapperConfigurator.Derive(lines, roles, new MapperSettings(), c => c == Cyan ? "bold cyan" : null);
        Assert.Equal("bold cyan", settings.NameColor);
        Assert.True(settings.CaptureName);
        Assert.True(settings.CaptureDescription);
        Assert.Equal(TextCaptureOptions.DefaultExitPattern, settings.ExitPattern);
        Assert.False(settings.BlankLineEndsParagraph); // the blank line before the exits is inside the room
        Assert.False(settings.ExitsBeforeDescription);
        Assert.Equal("", settings.PromptPattern); // the prompt comes with GA: nothing to match
        Assert.Equal("", settings.VnumPattern); // "(G)" is no room number

        var check = MapperConfigurator.Check(lines, roles, settings, spec => spec == "bold cyan" ? Cyan : null);
        Assert.True(check.IsOk, string.Join(" ", check.Problems));
        Assert.Equal("The Aylor Grand Bazaar (G)", check.Room!.Name);
        Assert.Equal("   Merchants from every corner of the realm crowd this square, shouting\r\ntheir prices over the din of the crowd.",
            check.Room.Description);
        Assert.Equal(["north", "east", "south", "west"], check.Room.Exits!.Select(e => e.Direction));
    }

    [Fact]
    public void Without_colours_the_name_is_the_first_line_of_the_block_before_the_exits()
    {
        List<ConfigLine> lines =
        [
            new("Market Street"),
            new("Colourful stalls line both sides of the street."),
            new("[Exits: north south west]"),
            new("<100hp 80m 120mv>"),
        ];
        var roles = MapperConfigurator.Propose(lines);
        Assert.Equal([Role.Name, Role.Description, Role.Exits, Role.Prompt], roles);
        var settings = MapperConfigurator.Derive(lines, roles, new MapperSettings());
        Assert.Equal("", settings.NameColor);
        Assert.Equal(0, settings.NameLine);
        Assert.True(settings.BlankLineEndsParagraph);
        Assert.Equal("", settings.PromptPattern); // cMUD's automatic detection recognises it
        Assert.True(MapperConfigurator.Check(lines, roles, settings).IsOk);
    }

    [Fact]
    public void Exits_right_after_the_name_put_the_description_after_them()
    {
        List<ConfigLine> lines =
        [
            new("The Dark Cave"),
            new("Obvious exits: north, down"),
            new("It is pitch black here. Water drips somewhere."),
            new(">"),
        ];
        var roles = MapperConfigurator.Propose(lines);
        Assert.Equal([Role.Name, Role.Exits, Role.Description, Role.Prompt], roles);
        var settings = MapperConfigurator.Derive(lines, roles, new MapperSettings());
        Assert.True(settings.ExitsBeforeDescription);
        var check = MapperConfigurator.Check(lines, roles, settings);
        Assert.True(check.IsOk, string.Join(" ", check.Problems));
        Assert.Equal("It is pitch black here. Water drips somewhere.", check.Room!.Description);
    }

    [Fact]
    public void An_exit_line_the_standard_pattern_misses_gets_a_pattern_from_its_keyword()
    {
        List<ConfigLine> lines =
        [
            new("Temple Square", Cyan),
            new("A wide square before the temple."),
            new("You see exits leading north, east and down."),
            new("Health 100 Mana 50 Moves 120 >"),
        ];
        var roles = MapperConfigurator.Propose(lines);
        // The prompt has more letters than numbers and no GA: nothing says it is one, so the user marks it.
        Assert.Equal([Role.Name, Role.Description, Role.Exits, Role.None], roles);
        roles[3] = Role.Prompt;
        var settings = MapperConfigurator.Derive(lines, roles, new MapperSettings());
        Assert.Equal(@"^\s*You\s+see\s+exits\s+leading\s*(.*?)\s*\.\s*$", settings.ExitPattern);
        // cMUD's automatic detection misses it, so it gets a pattern.
        Assert.Equal(@"^Health\s+\d+\s+Mana\s+\d+\s+Moves\s+\d+\s+>", settings.PromptPattern);
        Assert.Equal("#00FFFF", settings.NameColor); // no colour name given: the colour itself
        var check = MapperConfigurator.Check(lines, roles, settings);
        Assert.True(check.IsOk, string.Join(" ", check.Problems));
        Assert.Equal(["north", "east", "down"], check.Room!.Exits!.Select(e => e.Direction));
    }

    [Fact]
    public void A_line_of_directions_only_is_an_exit_line_with_doors_in_brackets()
    {
        Assert.True(MapperConfigurator.LooksLikeExitLine("north east (south)"));
        Assert.False(MapperConfigurator.LooksLikeExitLine("North Road"));
        Assert.False(MapperConfigurator.LooksLikeExitLine("You can see a path leading north from here."));
        var pattern = MapperConfigurator.ExitPatternFor("north east (south)", TextCaptureOptions.DefaultExitPattern);
        var capture = new ParagraphRoomCapture(new MapperSettings { ExitPattern = pattern }.ToTextCaptureOptions());
        var room = capture.Parse(["A Quiet Lane", "Hedges line the lane.", "north east (south)"]);
        Assert.NotNull(room);
        Assert.Equal(["north", "east", "south"], room.Exits!.Select(e => e.Direction));
        Assert.True(room.Exits![2].IsDoor);
    }

    [Fact]
    public void A_room_number_in_brackets_after_the_name_becomes_the_vnum_pattern()
    {
        List<ConfigLine> lines = [new("Recall Room [3001]", Cyan), new("A small room."), new("Exits: north."), new("<>", IsPrompt: true)];
        var roles = MapperConfigurator.Propose(lines);
        var settings = MapperConfigurator.Derive(lines, roles, new MapperSettings());
        Assert.Equal(@"\[\s*#?(\d+)\s*\]\s*$", settings.VnumPattern);
        var check = MapperConfigurator.Check(lines, roles, settings);
        Assert.True(check.IsOk, string.Join(" ", check.Problems));
        Assert.Equal(3001, check.Room!.Vnum);
        Assert.Equal("Recall Room", check.Room.Name);
    }

    [Fact]
    public void Reconfigure_proposes_what_the_current_settings_find()
    {
        // The current settings take the room name from line 1 of the paragraph (after a one-line banner the MUD prints).
        List<ConfigLine> lines =
        [
            new("-- Entering the Forest --"),
            new("Forest Path"),
            new("Tall trees surround you."),
            new("Exits: north south"),
            new("> ", IsPrompt: true),
        ];
        var current = new MapperSettings { NameLine = 1 };
        var roles = MapperConfigurator.Propose(lines, current);
        Assert.Equal([Role.None, Role.Name, Role.Description, Role.Exits, Role.Prompt], roles);
        // Without them the block before the exits starts at the banner.
        Assert.Equal(Role.Name, MapperConfigurator.Propose(lines)[0]);
        // Detecting no description (a MUD in brief mode) leaves the description out.
        var brief = MapperConfigurator.Propose(lines, current, detectDescription: false);
        Assert.DoesNotContain(Role.Description, brief);
        var derived = MapperConfigurator.Derive(lines, brief, current);
        Assert.False(derived.CaptureDescription);
        Assert.Equal(1, derived.NameLine);
    }

    [Fact]
    public void A_marking_the_settings_cannot_reproduce_is_reported()
    {
        var lines = Aardwolf();
        var roles = MapperConfigurator.Propose(lines);
        roles[2] = Role.None; // the first description line left out: the capture takes every line between name and exits
        var settings = MapperConfigurator.Derive(lines, roles, new MapperSettings());
        var check = MapperConfigurator.Check(lines, roles, settings);
        Assert.False(check.IsOk);
        Assert.Contains(check.Problems, p => p.Contains("also takes", StringComparison.Ordinal));
        roles[5] = Role.None;
        Assert.Contains("exit line", MapperConfigurator.Check(lines, roles, settings).Problems.Single(), StringComparison.Ordinal);
    }

    [Fact]
    public void Deriving_keeps_what_the_marking_does_not_decide()
    {
        var baseline = new MapperSettings
        {
            FailurePatterns = ["^Nope$"], SlowWalkTimeoutMs = 9000, UseCmudColors = true, NamePattern = "^Nothing like this$",
            NameEndsWithPeriod = true, PromptChar = "T",
        };
        var lines = Aardwolf();
        var settings = MapperConfigurator.Derive(lines, MapperConfigurator.Propose(lines), baseline);
        Assert.Equal(["^Nope$"], settings.FailurePatterns);
        Assert.Equal(9000, settings.SlowWalkTimeoutMs);
        Assert.True(settings.UseCmudColors);
        Assert.Equal("", settings.NamePattern); // it does not match the name line
        Assert.False(settings.NameEndsWithPeriod); // the name has no period
        Assert.Equal("", settings.PromptChar); // "The Aylor…" starts with T: the prompt char would end the room there
        Assert.Equal(["^Nope$"], baseline.FailurePatterns); // the baseline is not changed

        var reset = baseline.WithDefaultTextCapture();
        Assert.Equal("", reset.NamePattern);
        Assert.False(reset.NameEndsWithPeriod);
        Assert.Equal(["^Nope$"], reset.FailurePatterns);
        Assert.True(reset.UseCmudColors);
    }

    [Fact]
    public void The_capture_drops_blank_lines_around_the_description()
    {
        var capture = new ParagraphRoomCapture(new TextCaptureOptions { BlankLineEndsParagraph = false });
        var room = capture.Parse(["Hall", "", "A long hall.", "", "Exits: east"]);
        Assert.Equal("A long hall.", room!.Description);
    }
}
