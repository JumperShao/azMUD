using System.Text.Json.Nodes;
using AzMud.App.Claude;
using AzMud.App.Tests.Support;
using AzMud.Core.Model;

namespace AzMud.App.Tests;

/// <summary>
/// Claude changing the user's own settings: an update names the setting by the id list_settings shows and gives only
/// what changes (the rest stays, the language too unless asked); a delete names it; both are checked as new settings
/// are, and an update that changes nothing, an unknown id or a different kind is an error. The ClaudeLanguage preference
/// sets the language of new settings and Claude's instructions. The before/after diff.
/// </summary>
public class ClaudeEditTests
{
    private static (ClaudeContextSnapshot Context, Trigger Trigger, Alias Alias) Session(ScriptLanguage language = ScriptLanguage.ZScript)
    {
        var trigger = new Trigger { Pattern = "^You are hungry", Script = "eat bread", Flags = TriggerFlags.OnLine | TriggerFlags.CaseSensitive, Priority = 3, Comment = "mine" };
        var alias = new Alias { Name = "heal", Script = "zs.send('cast heal')", Language = ScriptLanguage.Lua };
        var context = new ClaudeContextSnapshot
        {
            Session = ClaudeSessionInfo.Offline("Test"),
            Settings = [ClaudeContextSnapshot.DescribeWithItem(trigger.Clone(newIds: false), "Food"), ClaudeContextSnapshot.DescribeWithItem(alias.Clone(newIds: false), "Combat")],
            Classes = ["Food", "Combat"],
            DefaultLanguage = language,
        };
        return (context, trigger, alias);
    }

    private static ProposalResult Propose(ClaudeContextSnapshot context, string json) => ClaudeProposals.Validate(JsonNode.Parse(json), context);

    [Fact]
    public void An_update_changes_only_what_it_gives_and_keeps_the_rest()
    {
        var (context, trigger, _) = Session();
        var id = context.ShortId(context.Settings[0]);
        Assert.True(id.Length >= 8 && trigger.Id.StartsWith(id, StringComparison.Ordinal)); // the short id Claude sees
        var result = Propose(context, $$"""{"settings":[{"action":"update","id":"{{id}}","script":"get bread bag\neat bread","explanation":"Takes the bread out first."}]}""");
        Assert.True(result.IsValid, string.Join("; ", result.Errors));
        var change = Assert.Single(result.Settings);
        Assert.Equal(ProposalAction.Update, change.Action);
        Assert.Equal(trigger.Id, change.TargetId);
        var after = Assert.IsType<Trigger>(change.Item);
        Assert.Equal("get bread bag\neat bread", after.Script);
        Assert.Equal(("^You are hungry", TriggerFlags.OnLine | TriggerFlags.CaseSensitive, 3, "mine"), (after.Pattern, after.Flags, after.Priority, after.Comment));
        Assert.Equal("Food", change.ClassPath); // its class, unless the change names another
        Assert.Equal("eat bread", ((Trigger)change.Before!).Script);

        // An option given changes only that flag; a class given moves it.
        var moved = Propose(context, $$"""{"settings":[{"action":"update","id":"{{trigger.Id}}","class":"Food/Meals","options":{"case_sensitive":false,"prompt":true},"explanation":"x"}]}""").Settings.Single();
        Assert.Equal(TriggerFlags.OnLine | TriggerFlags.OnPrompt, ((Trigger)moved.Item).Flags);
        Assert.Equal("Food/Meals", moved.ClassPath);
    }

    [Fact]
    public void An_update_keeps_the_settings_language_and_new_settings_take_the_preferences()
    {
        var (context, _, alias) = Session(language: ScriptLanguage.ZScript);
        var change = Propose(context, $$"""{"settings":[{"action":"update","id":"{{alias.Id}}","script":"zs.send('cast heal self')","explanation":"Heals yourself."}]}""").Settings.Single();
        Assert.Equal(ScriptLanguage.Lua, ((Alias)change.Item).Language); // Lua stays Lua with zScript preferred
        // Converting is asked for explicitly.
        var converted = Propose(context, $$"""{"settings":[{"action":"update","id":"{{alias.Id}}","script":"cast heal self","language":"zscript","explanation":"In zScript."}]}""").Settings.Single();
        Assert.Equal(ScriptLanguage.ZScript, ((Alias)converted.Item).Language);

        // New settings: the preference's language unless the proposal names one.
        var (luaContext, _, _) = Session(language: ScriptLanguage.Lua);
        Assert.Equal(ScriptLanguage.Lua, ((Alias)Propose(luaContext, """{"settings":[{"kind":"alias","name":"x","script":"zs.send('look')","explanation":"e"}]}""").Settings.Single().Item).Language);
        Assert.Equal(ScriptLanguage.ZScript, ((Alias)Propose(luaContext, """{"settings":[{"kind":"alias","name":"x","script":"look","language":"zscript","explanation":"e"}]}""").Settings.Single().Item).Language);
        Assert.Equal(ScriptLanguage.ZScript, ((Alias)Propose(context, """{"settings":[{"kind":"alias","name":"x","script":"look","explanation":"e"}]}""").Settings.Single().Item).Language);

        // Claude's instructions follow the preference.
        Assert.Contains("write new settings in Lua", ClaudePrompts.SystemFor(ScriptLanguage.Lua));
        Assert.Contains("write new settings in zScript", ClaudePrompts.SystemFor(ScriptLanguage.ZScript));
        Assert.Contains("keep its language unless the user asks to convert it", ClaudePrompts.SystemFor(ScriptLanguage.ZScript));
    }

    [Fact]
    public void Deletes_and_what_makes_an_update_unusable()
    {
        var (context, trigger, alias) = Session();
        var delete = Propose(context, $$"""{"settings":[{"action":"delete","id":"{{alias.Id}}","explanation":"The trigger does this now."}]}""").Settings.Single();
        Assert.Equal((ProposalAction.Delete, alias.Id, "Combat"), (delete.Action, delete.TargetId, delete.ClassPath));

        static string Errors(ProposalResult r) => string.Join(" | ", r.Errors);
        Assert.Contains("needs the setting's \"id\"", Errors(Propose(context, """{"settings":[{"action":"update","script":"x","explanation":"e"}]}""")));
        Assert.Contains("no setting with id", Errors(Propose(context, """{"settings":[{"action":"update","id":"nope1234","script":"x","explanation":"e"}]}""")));
        Assert.Contains("is a trigger, not a alias", Errors(Propose(context, $$"""{"settings":[{"action":"update","id":"{{trigger.Id}}","kind":"alias","script":"x","explanation":"e"}]}""")));
        Assert.Contains("changes nothing", Errors(Propose(context, $$"""{"settings":[{"action":"update","id":"{{trigger.Id}}","script":"eat bread","explanation":"e"}]}""")));
        Assert.Contains("script", Errors(Propose(context, $$"""{"settings":[{"action":"update","id":"{{trigger.Id}}","script":"#IF (1) {x","explanation":"e"}]}""")));
        Assert.Contains("changed twice", Errors(Propose(context, $$"""{"settings":[{"action":"update","id":"{{trigger.Id}}","script":"a","explanation":"e"},{"action":"delete","id":"{{trigger.Id}}","explanation":"e"}]}""")));
        Assert.Contains("\"action\" must be", Errors(Propose(context, """{"settings":[{"action":"rename","explanation":"e"}]}""")));
        Assert.Contains("explanation", Errors(Propose(context, $$"""{"settings":[{"action":"delete","id":"{{trigger.Id}}"}]}""")));

        // A new setting that duplicates one points Claude at the one to change.
        var duplicate = Propose(context, """{"settings":[{"kind":"alias","name":"heal","script":"cast heal","explanation":"e"}]}""").Settings.Single();
        Assert.Contains($"(id {alias.Id})", duplicate.Warnings.Single());
    }

    [Fact]
    public void The_server_lists_ids_and_finds_settings_by_them()
    {
        var (context, trigger, _) = Session();
        var server = new AzMudMcpServer(context);
        var list = FakeClaudeRunner.Call(server, "list_settings").Text;
        Assert.Contains(context.ShortId(context.Settings[0]) + "  trigger ^You are hungry", list);
        var one = FakeClaudeRunner.Call(server, "get_setting", new JsonObject { ["id"] = context.ShortId(context.Settings[0]) });
        Assert.False(one.IsError);
        Assert.Contains("eat bread", one.Text);
        Assert.Contains("(id ", one.Text);
        Assert.True(FakeClaudeRunner.Call(server, "get_setting", new JsonObject { ["id"] = "zzzzzzzz" }).IsError);
        Assert.Contains("1 to update", FakeClaudeRunner.Call(server, "propose_settings", JsonNode.Parse($$"""
            {"settings":[{"action":"update","id":"{{trigger.Id}}","script":"eat cake","explanation":"Cake."}]}
            """)!.AsObject()).Text);
    }

    [Fact]
    public void The_diff_shows_the_fields_and_the_script_lines_that_change()
    {
        Assert.Equal(
            [new DiffLine(DiffKind.Same, "#IF (@hp < 50) {"), new DiffLine(DiffKind.Removed, "  cast heal"), new DiffLine(DiffKind.Added, "  quaff heal"),
             new DiffLine(DiffKind.Added, "  #ECHO healed"), new DiffLine(DiffKind.Same, "}")],
            ClaudeDiff.Lines("#IF (@hp < 50) {\n  cast heal\n}", "#IF (@hp < 50) {\n  quaff heal\n  #ECHO healed\n}"));
        Assert.Equal([new DiffLine(DiffKind.Added, "look")], ClaudeDiff.Lines("", "look"));

        var before = new Trigger { Pattern = "^You are hungry", Flags = TriggerFlags.OnLine, Script = "x" };
        var after = new Trigger { Pattern = "^You are (very )?hungry", Flags = TriggerFlags.OnLine | TriggerFlags.OnPrompt, Script = "x", Enabled = false };
        var fields = ClaudeDiff.Fields(before, "Food", after, "Food/Meals");
        Assert.Contains(new FieldChange("pattern", "^You are hungry", "^You are (very )?hungry"), fields);
        Assert.Contains(fields, f => f.Field == "flags");
        Assert.Contains(new FieldChange("enabled", "yes", "no"), fields);
        Assert.Contains(new FieldChange("class", "Food", "Food/Meals"), fields);
        Assert.DoesNotContain(fields, f => f.Field == "name"); // an unnamed trigger's pattern is shown once
    }
}
