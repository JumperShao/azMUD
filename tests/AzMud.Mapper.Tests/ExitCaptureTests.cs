using AzMud.Mapper.Services;
using AzMud.Mapper.Tracking;

namespace AzMud.Mapper.Tests;

/// <summary>
/// cMUD's Room Exits options for the text capture: Multiline Exits, Exit in Prompt and Exit in Room Name
/// (Map Preferences › Configuration › Room Exits).
/// </summary>
public sealed class ExitCaptureTests
{
    private static (ParagraphRoomCapture Capture, List<RoomObservation> Rooms) Capture(Action<TextCaptureOptions> configure)
    {
        var options = new TextCaptureOptions { IsExpectingRoom = () => true };
        configure(options);
        var capture = new ParagraphRoomCapture(options);
        var rooms = new List<RoomObservation>();
        capture.RoomDetected += (_, r) => rooms.Add(r);
        return (capture, rooms);
    }

    private static string[] Exits(RoomObservation room) => room.Exits!.Select(e => e.Direction).ToArray();

    [Fact]
    public void Multiline_exits_wrapped_onto_the_next_line_are_one_list()
    {
        var (capture, rooms) = Capture(o => o.MultiLineExits = true);
        foreach (var line in new[] { "Market Street", "Colourful stalls line both sides of the street.", "[Exits: north east", "south west (up)]" })
            capture.ProcessLine(line);
        Assert.Empty(rooms); // the room ends with the paragraph, not the exit line
        capture.ProcessLine("<100hp>", isPrompt: true);
        var room = Assert.Single(rooms);
        Assert.Equal("Market Street", room.Name);
        Assert.Equal("Colourful stalls line both sides of the street.", room.Description);
        Assert.Equal(["north", "east", "south", "west", "up"], Exits(room));
        Assert.True(room.Exits![4].IsDoor);
    }

    [Fact]
    public void Multiline_exits_one_per_line_take_each_lines_direction()
    {
        var (capture, rooms) = Capture(o => o.MultiLineExits = true);
        foreach (var line in new[]
                 {
                     "The Village Green", "Grass, and a pond.", "Obvious exits:", "North   - The Church", "East    - Main Street",
                     "Down    - A Cellar", "A duck is here.", "",
                 })
            capture.ProcessLine(line);
        var room = Assert.Single(rooms);
        Assert.Equal(["North", "East", "Down"], Exits(room));
        Assert.Equal("Grass, and a pond.", room.Description);
    }

    [Fact]
    public void Multiline_exits_before_the_description_leave_the_description_alone()
    {
        var (capture, rooms) = Capture(o =>
        {
            o.MultiLineExits = true;
            o.ExitsBeforeDescription = true;
        });
        foreach (var line in new[] { "Harbour Walk", "Exits:", "north", "south", "Gulls cry overhead.", "" })
            capture.ProcessLine(line);
        var room = Assert.Single(rooms);
        Assert.Equal(["north", "south"], Exits(room));
        Assert.Equal("Gulls cry overhead.", room.Description);
    }

    [Fact]
    public void Without_the_option_the_first_exit_line_ends_the_room_as_before()
    {
        var (capture, rooms) = Capture(_ => { });
        foreach (var line in new[] { "Market Street", "Stalls.", "[Exits: north east", "south west]" })
            capture.ProcessLine(line);
        Assert.Equal(["north", "east"], Exits(Assert.Single(rooms)));
    }

    [Fact]
    public void Exits_in_the_prompt_are_the_rooms_when_it_has_no_exit_line()
    {
        var (capture, rooms) = Capture(o => o.ExitsInPrompt = true);
        capture.ProcessLine("Temple of the Dawn");
        capture.ProcessLine("Marble columns rise towards a painted ceiling.");
        Assert.Empty(rooms);
        capture.ProcessLine("<100hp 80mv Exits: north, south>", isPrompt: true);
        var room = Assert.Single(rooms);
        Assert.Equal("Temple of the Dawn", room.Name);
        Assert.Equal("Marble columns rise towards a painted ceiling.", room.Description);
        Assert.Equal(["north", "south"], Exits(room));

        // A prompt without exits makes no room of the paragraph.
        capture.ProcessLine("You say hello.");
        capture.ProcessLine("<100hp 80mv>", isPrompt: true);
        Assert.Single(rooms);

        // Switched off: the prompt's exits are not used.
        var (plain, none) = Capture(_ => { });
        plain.ProcessLine("Temple of the Dawn");
        plain.ProcessLine("<100hp Exits: north>", isPrompt: true);
        Assert.Empty(none);
    }

    [Fact]
    public void Exits_in_the_room_name_are_taken_off_the_name()
    {
        var (capture, rooms) = Capture(o => o.ExitsInName = true);
        foreach (var line in new[] { "Market Street (n, e, s)", "Colourful stalls line both sides of the street.", "" })
            capture.ProcessLine(line);
        var room = Assert.Single(rooms);
        Assert.Equal("Market Street", room.Name);
        Assert.Equal(["n", "e", "s"], Exits(room));
        Assert.Equal("Colourful stalls line both sides of the street.", room.Description);

        capture.ProcessLine("Spice Market [Exits: west east]");
        capture.ProcessLine("Pepper.");
        capture.ProcessLine("<100hp>", isPrompt: true);
        Assert.Equal("Spice Market", rooms[^1].Name);
        Assert.Equal(["west", "east"], Exits(rooms[^1]));

        // A name with no exits is no room (nothing says where its exits are).
        capture.ProcessLine("A Plain Room");
        capture.ProcessLine("");
        Assert.Equal(2, rooms.Count);
    }

    [Fact]
    public void The_options_are_session_settings_that_survive_saving_and_the_config_text()
    {
        var settings = new MapperSettings { MultiLineExits = true, ExitsInPrompt = true, ExitsInName = true };
        var options = new Dictionary<string, string>();
        settings.Save(options);
        Assert.Equal("1", options["azmud.mapper.capture.exits.multiline"]);
        var loaded = MapperSettings.Load(options);
        Assert.True(loaded.MultiLineExits && loaded.ExitsInPrompt && loaded.ExitsInName);
        var text = MapperSettings.FromConfigText(settings.ToConfigText())!;
        Assert.True(text.MultiLineExits && text.ExitsInPrompt && text.ExitsInName);
        var capture = loaded.ToTextCaptureOptions();
        Assert.True(capture.MultiLineExits && capture.ExitsInPrompt && capture.ExitsInName);
        Assert.False(new MapperSettings().ToTextCaptureOptions().MultiLineExits);
        Assert.False(loaded.WithDefaultTextCapture().ExitsInName);
    }
}
