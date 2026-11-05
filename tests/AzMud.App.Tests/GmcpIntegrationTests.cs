using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.Core.Model;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// GMCP end to end against the in-process <see cref="LoopbackMud"/>: the standard handshake with nothing MUD-specific,
/// cMUD's GMCP triggers and %gmcp over merged data, Lua's gmcp table, and the debugger's GMCP tab.
/// </summary>
public class GmcpIntegrationTests
{
    [AvaloniaFact]
    public async Task Handshake_is_standard_and_sends_nothing_mud_specific()
    {
        await using var h = await LoopbackHarness.StartAsync();
        await Ui.WaitUntil(() => h.Mud.GmcpReceived.Any(m => m.StartsWith("Core.Supports.Set", StringComparison.Ordinal)), what: "handshake");
        var sent = h.Mud.GmcpReceived;
        Assert.StartsWith("Core.Hello {\"client\":\"azMUD\",\"version\":\"", sent[0]);
        Assert.StartsWith("Core.Supports.Set [\"Char 1\"", sent[1]);
        await Task.Delay(50);
        Assert.Equal(2, h.Mud.GmcpReceived.Count); // no "request room" or other MUD-specific request
    }

    [AvaloniaFact]
    public async Task Gmcp_triggers_percent_gmcp_and_lua_see_merged_case_insensitive_data()
    {
        var mana = 80;
        var first = true;
        // Aardwolf-shaped lowercase char.vitals; after the first prompt only hp is sent (a delta).
        var mud = new LoopbackMud
        {
            Vitals = () =>
            {
                var json = first ? $"{{\"hp\":100,\"mana\":{mana}}}" : "{\"hp\":42}";
                first = false;
                return json;
            },
        };
        await using var h = await LoopbackHarness.StartAsync(mud: mud, configure: p =>
        {
            p.Root.Add(new Trigger
            {
                Pattern = "^Char\\.Vitals$", PatternType = TriggerPatternType.Regex, TriggerType = TriggerConditionType.Gmcp,
                Script = "#var hp %gmcp.Char.Vitals.hp;#var mana %gmcp.char.vitals.mana;#var what {%gmcp.module/%gmcp.message};#var old %gmcp.olddata.hp",
            });
        });

        // The first vitals come with the first prompt; each command's prompt then sends the delta.
        h.ViewModel.Input.Submit("look");
        await Ui.WaitUntil(() => h.Scripting!.ZScript.GetVariable("hp").AsString() == "42", what: "the delta");
        Assert.Equal("80", h.Scripting!.ZScript.GetVariable("mana").AsString()); // merged: kept from the first message
        Assert.Equal("char/vitals", h.Scripting.ZScript.GetVariable("what").AsString());
        Assert.Contains(h.Scripting.ZScript.GetVariable("old").AsString(), (string[])["100", "42"]); // %gmcp.olddata
        Assert.Equal("{\"hp\":42,\"mana\":80}", h.Client.GmcpData["Char.Vitals"]);

        h.Scripting.Lua.Execute("luahp = gmcp.Char.Vitals.hp + gmcp.char.vitals.mana", new AzMud.Core.Scripting.ScriptContext());
        Assert.Equal(122L, h.Scripting.Lua.Run("return luahp", new AzMud.Core.Scripting.ScriptContext()));
    }

    [AvaloniaFact]
    public async Task The_debugger_lists_gmcp_packages_and_their_data()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var debugger = h.ViewModel.Active.Debugger;
        debugger.IsGmcpTabSelected = true;
        await Ui.WaitUntil(() => { debugger.RefreshGmcp(); return debugger.GmcpPackages.Count > 0; }, what: "packages");
        var room = debugger.GmcpPackages.First(r => r.Package.Equals("Room.Info", StringComparison.OrdinalIgnoreCase));
        debugger.SelectedGmcpPackage = room;
        Assert.Contains("\"num\":", debugger.GmcpDetail);
        Assert.Contains("\n", debugger.GmcpDetail); // indented
        Assert.StartsWith("Supports: Char 1", debugger.GmcpSummary);
    }

    [AvaloniaFact]
    public async Task The_documented_aardwolf_room_request_recipe_works_as_a_user_trigger()
    {
        // docs/reference/gmcp.md: Aardwolf does not resend room.info after a link-dead reconnect. The client does not
        // know that; the user's own GMCP trigger asks once the character's data starts to arrive.
        var mud = new LoopbackMud { SendRoomOnConnect = false, Vitals = () => "{\"hp\":100}" };
        await using var h = await LoopbackHarness.StartAsync(mud: mud, withMap: false);
        // The two lines from the doc, as typed (the onConnect handler is run by hand: the connection is already open).
        h.Scripting!.ZScript.Execute("#EVENT onConnect {#VAR roomAsked 0}", new AzMud.Core.Scripting.ScriptContext());
        h.Scripting.ZScript.Execute("""
            #TRIGGER {^char\.} {#IF (!@roomAsked and %gmcp.room.info.num = "") {#VAR roomAsked 1;#SENDGMCP {request room}}} "" {gmcp|regex}
            """, new AzMud.Core.Scripting.ScriptContext());
        h.Client.RaiseEvent("onConnect", "loopback", "localhost", "0");
        Assert.Contains(h.Profile.All<Trigger>(), t => t.TriggerType == TriggerConditionType.Gmcp && t.PatternType == TriggerPatternType.Regex);
        Assert.False(h.Client.GmcpData.ContainsKey("Room.Info"));
        h.ViewModel.Input.Submit("score"); // not a room command: only a prompt, with char.vitals before it
        await Ui.WaitUntil(() => h.Client.GmcpData.ContainsKey("Room.Info"), what: "room.info after the request");
        h.ViewModel.Input.Submit("score");
        await Task.Delay(100);
        Ui.Drain();
        Assert.Single(h.Mud.GmcpReceived, m => m == "request room");
    }
}
