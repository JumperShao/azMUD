using System.Text.Json.Nodes;
using AzMud.App.Claude;
using AzMud.Core.Model;

namespace AzMud.App.Tests;

/// <summary>
/// Turning Claude's proposals into azMUD settings (<see cref="ClaudeProposals"/>): each kind with its fields and options,
/// the class, and what makes a proposal unusable (errors Claude must fix) or worth a word to the user (warnings).
/// </summary>
public class ClaudeProposalTests
{
    private static ClaudeContextSnapshot Context(string target = "", bool zmud = false, params ClaudeSettingInfo[] existing) => new()
    {
        Session = ClaudeSessionInfo.Offline("Test") with { ZMudCompatible = zmud },
        Settings = existing,
        TargetClass = target,
    };

    private static (SettingItem? Item, string ClassPath, List<string> Errors, List<string> Warnings) Convert(string json, ClaudeContextSnapshot? context = null)
    {
        var c = ClaudeProposals.Convert(ClaudeProposals.Read(JsonNode.Parse(json)!.AsObject()), context ?? Context());
        return (c.Item, c.ClassPath, c.Errors, c.Warnings.ToList());
    }

    [Fact]
    public void A_trigger_with_its_options()
    {
        var (item, path, errors, warnings) = Convert("""
            {"kind":"Trigger","name":"hunger","pattern":"^You are (\\w+) hungry","script":"eat bread","class":"Food",
             "explanation":"Eats.","options":{"regex":true,"prompt":"yes","case_sensitive":true,"repeat":true,"stop":true,"priority":5,"enabled":false}}
            """);
        Assert.Empty(errors);
        Assert.Empty(warnings);
        Assert.Equal("Food", path);
        var t = Assert.IsType<Trigger>(item);
        Assert.Equal("hunger", t.Name);
        Assert.Equal(TriggerPatternType.Regex, t.PatternType);
        Assert.Equal(TriggerFlags.OnLine | TriggerFlags.OnPrompt | TriggerFlags.CaseSensitive | TriggerFlags.RepeatMatches | TriggerFlags.StopFurther, t.Flags);
        Assert.Equal(5, t.Priority);
        Assert.False(t.Enabled);
        Assert.Equal("Eats.", t.Comment); // the explanation stays with the setting

        var input = Assert.IsType<Trigger>(Convert("""{"kind":"trigger","pattern":"^kill *","script":"#ECHO attacking","explanation":"x","options":{"input":true}}""").Item);
        Assert.Equal(TriggerConditionType.CommandInput, input.TriggerType);
        Assert.Contains("never fires", Convert("""{"kind":"trigger","pattern":"x","script":"y","explanation":"z","options":{"newline":false}}""").Errors.Single());
    }

    [Fact]
    public void Aliases_macros_variables_events_functions_buttons_and_alarms()
    {
        var alias = Assert.IsType<Alias>(Convert("""{"kind":"alias","name":"kk","parameters":["$target"],"script":"kill $target","explanation":"Kills.","language":"zscript"}""").Item);
        Assert.Equal(["$target"], alias.Parameters);
        var macro = Assert.IsType<Macro>(Convert("""{"kind":"macro","name":"ctrl-f5","script":"flee","explanation":"Flees."}""").Item);
        Assert.Equal("CTRL-F5", macro.Key);
        var v = Assert.IsType<Variable>(Convert("""{"kind":"variable","name":"@food","value":"bread|cake","options":{"type":"stringlist"},"explanation":"Foods."}""").Item);
        Assert.Equal(("food", "bread|cake", VariableType.StringList), (v.Name, v.Value, v.Type));
        var e = Assert.IsType<EventSetting>(Convert("""{"kind":"event","name":"onConnect","script":"look","explanation":"Looks."}""").Item);
        Assert.Equal("onConnect", e.EventName);
        var f = Assert.IsType<FunctionSetting>(Convert("""{"kind":"function","name":"double","parameters":"$n","script":"#RETURN ($n*2)","explanation":"Doubles."}""").Item);
        Assert.Equal(["$n"], f.Parameters);
        var b = Assert.IsType<Button>(Convert("""{"kind":"button","caption":"Heal","script":"cast heal","explanation":"Heals.","options":{"toggle":true,"off_caption":"Stop","off_script":"stop"}}""").Item);
        Assert.Equal((ButtonType.Toggle, "Heal", "Stop", "stop"), (b.Type, b.Caption, b.OffCaption, b.OffScript));
        var a = Assert.IsType<Alarm>(Convert("""{"kind":"alarm","pattern":"*30","script":"save","explanation":"Saves."}""").Item);
        Assert.Equal("*30", a.TimeSpec);
        var lua = Assert.IsType<Alias>(Convert("""{"kind":"alias","name":"hi","script":"zs.send('say hi')","language":"lua","explanation":"Hi."}""").Item);
        Assert.Equal(ScriptLanguage.Lua, lua.Language);
    }

    [Fact]
    public void Unusable_proposals_are_errors()
    {
        static string Error(string json) => string.Join(" | ", Convert(json).Errors);
        Assert.Contains("needs a \"name\"", Error("""{"kind":"alias","script":"x","explanation":"e"}"""));
        Assert.Contains("cannot contain spaces", Error("""{"kind":"alias","name":"eat now","script":"x","explanation":"e"}"""));
        Assert.Contains("needs a \"pattern\"", Error("""{"kind":"trigger","script":"x","explanation":"e"}"""));
        Assert.Contains("is not a key name", Error("""{"kind":"macro","name":"Hyper-Q","script":"x","explanation":"e"}"""));
        Assert.Contains("\"script\" is empty", Error("""{"kind":"event","name":"onConnect","explanation":"e"}"""));
        Assert.Contains("is not one azMUD runs", Error("""{"kind":"alias","name":"a","script":"x","language":"python","explanation":"e"}"""));
        Assert.Contains("\"explanation\" is required", Error("""{"kind":"alias","name":"a","script":"x"}"""));
        Assert.Contains("is not auto, string", Error("""{"kind":"variable","name":"v","options":{"type":"blob"},"explanation":"e"}"""));
        Assert.Contains("an alarm needs its time", Error("""{"kind":"alarm","pattern":"soon","script":"x","explanation":"e"}"""));
        Assert.Contains("whole number", Error("""{"kind":"alias","name":"a","script":"x","explanation":"e","options":{"priority":"high"}}"""));
        // The real compilers: a script that does not parse, a regex that does not compile.
        Assert.Contains("script", Error("""{"kind":"alias","name":"a","script":"#IF (1) {x","explanation":"e"}"""));
        Assert.Contains("pattern", Error("""{"kind":"trigger","pattern":"([a-","options":{"regex":true},"script":"x","explanation":"e"}"""));
        Assert.Contains("script", Error("""{"kind":"alias","name":"a","script":"if then","language":"lua","explanation":"e"}"""));
    }

    [Fact]
    public void Duplicates_and_zMUD_constructs_are_warnings_and_the_class_defaults_to_the_target()
    {
        var context = Context("Combat", existing: ClaudeContextSnapshot.Describe(new Alias { Name = "kk" }, "Combat"));
        var (item, path, errors, warnings) = Convert("""{"kind":"alias","name":"KK","script":"kill %1","explanation":"e"}""", context);
        Assert.NotNull(item);
        Assert.Empty(errors);
        Assert.Equal("Combat", path);
        Assert.Contains(warnings, w => w.Contains("There is already a alias \"kk\" in Combat", StringComparison.Ordinal));
        // zMUD's @var = value is cMUD's comparison: a warning, not an error.
        Assert.NotEmpty(Convert("""{"kind":"alias","name":"z","script":"@hp = 5","explanation":"e"}""").Warnings);
        Assert.Equal("Food/Meals", Convert("""{"kind":"alias","name":"a","script":"x","class":" /Food\\Meals/ ","explanation":"e"}""").ClassPath);
    }

    [Fact]
    public void Validate_reads_the_whole_call_and_keeps_nothing_when_one_setting_is_wrong()
    {
        var context = Context();
        Assert.Contains("must be an array", ClaudeProposals.Validate(JsonNode.Parse("""{"settings":"x"}"""), context).Errors.Single());
        Assert.Contains("is empty", ClaudeProposals.Validate(JsonNode.Parse("""{"settings":[]}"""), context).Errors.Single());
        var tooMany = new JsonArray([.. Enumerable.Range(0, ClaudeProposals.MaxSettings + 1).Select(i => (JsonNode?)new JsonObject { ["kind"] = "alias" })]);
        Assert.Contains("At most", ClaudeProposals.Validate(new JsonObject { ["settings"] = tooMany }, context).Errors.Single());
        var mixed = ClaudeProposals.Validate(JsonNode.Parse("""
            {"settings":[{"kind":"alias","name":"ok","script":"look","explanation":"e"},{"kind":"alias","script":"look","explanation":"e"}]}
            """), context);
        Assert.False(mixed.IsValid);
        Assert.Empty(mixed.Settings);
        Assert.Single(mixed.Errors);
        var valid = ClaudeProposals.Validate(JsonNode.Parse("""{"settings":[{"kind":"alias","name":"ok","script":"look","explanation":"e"}]}"""), context);
        Assert.True(valid.IsValid);
        Assert.Equal("ok", valid.Settings.Single().Item.Name);
    }
}
