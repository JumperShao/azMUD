using AzMud.Core.Model;

namespace AzMud.App.Services;

/// <summary>Profiles created on first run so there is something to connect to and edit.</summary>
public static class SampleProfiles
{
    public const string DemoHost = "demo.azmud.invalid";

    public static bool IsDemo(Profile p) => string.Equals(p.Host, DemoHost, StringComparison.OrdinalIgnoreCase);

    public static Profile CreateDemo()
    {
        var p = new Profile { Name = "Demo World", Host = DemoHost, Port = 4000 };
        var root = p.Root;

        var general = root.Add(new ClassFolder { Name = "General" });
        general.Add(new Alias { Name = "gs", Script = "say Greetings, all!" });
        general.Add(new Alias { Name = "lk", Script = "look" });
        general.Add(new Variable { Name = "target", Value = "orc", Type = VariableType.String });
        general.Add(new Macro { Key = "F1", Script = "look" });
        general.Add(new Macro { Key = "F2", Script = "score;who" });

        var combat = root.Add(new ClassFolder { Name = "Combat" });
        combat.Add(new Trigger
        {
            Pattern = "^You feel a little hungry.",
            Script = "#echo Time to eat!",
            Flags = TriggerFlags.OnLine,
        });
        combat.Add(new Trigger
        {
            Name = "hpwatch",
            Pattern = @"^<(\d+)hp (\d+)m (\d+)mv>",
            PatternType = TriggerPatternType.Regex,
            Flags = TriggerFlags.OnPrompt,
            Script = "#if (%1 < 30) {#echo LOW HP!}",
        });
        combat.Add(new Alarm { Name = "tick", TimeSpec = "*60", Script = "#echo tick" });

        var buttons = root.Add(new ClassFolder { Name = "Buttons" });
        buttons.Add(new Button { Caption = "Look", Script = "look" });
        buttons.Add(new Button { Caption = "Who", Script = "who" });
        buttons.Add(new Button { Caption = "Score", Script = "score" });
        buttons.Add(new Button { Caption = "Colours", Script = "colors" });
        buttons.Add(new Button { Caption = "AFK on", OffCaption = "AFK off", Script = "say brb", OffScript = "say back", Type = ButtonType.Toggle });

        root.Add(new PathSetting { Name = "totemple", Speedwalk = "n" });
        root.Add(new EventSetting { EventName = "onConnect", Script = "#echo Connected!" });
        return p;
    }
}
