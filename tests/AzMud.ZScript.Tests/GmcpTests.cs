using AzMud.Core.Scripting;

namespace AzMud.ZScript.Tests;

/// <summary>cMUD's GMCP scripting: %gmcp (case-insensitive), the GMCP trigger variables, %gmcp_errors, #SENDGMCP.</summary>
public class GmcpTests : ScriptTestBase
{
    /// <summary>The context a GMCP trigger gets from the session: %0 = raw payload, the "%gmcp" local = cMUD's variables.</summary>
    private static ScriptContext TriggerContext(string raw, string module, string package, string message, string data, string olddata)
    {
        var ctx = new ScriptContext { Args = [raw] };
        ctx.Locals["%gmcp"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["module"] = module, ["package"] = package, ["message"] = message, ["data"] = data, ["olddata"] = olddata,
        };
        return ctx;
    }

    [Fact]
    public void Package_names_and_keys_are_case_insensitive()
    {
        Host.GmcpValues["char.vitals"] = "{\"hp\":100,\"maxhp\":120}"; // Aardwolf's lowercase
        Host.GmcpValues["Room.Info"] = "{\"name\":\"The Temple\",\"exits\":{\"n\":1235}}"; // IRE's capitals
        Assert.Equal("100 120 The Temple 1235", EchoOf("#say %gmcp.Char.Vitals.hp %gmcp.char.vitals.MAXHP %gmcp.room.info.name %gmcp.ROOM.Info.exits.n"));
        Assert.Equal("1", EvalText("%gmcp.char.vitals.hp < %gmcp.Char.Vitals.maxhp"));
    }

    [Fact]
    public void Gmcp_values_are_tables_that_scripts_can_walk()
    {
        Host.GmcpValues["Char.Items.List"] = "{\"location\":\"inv\",\"items\":[{\"id\":\"1\",\"name\":\"a sword\"},{\"id\":\"2\",\"name\":\"a shield\"}]}";
        Run("#forall %gmcp.char.items.list.items {#say {%i.name}}"); // Zugg's example: #forall ... { #print {%i.id} }
        Assert.Equal(["a sword", "a shield"], Host.Echoes);
        Host.EchoLines.Clear();
        Run("#forall %gmcp.char.items.list.items {#say %i.name}");
        Assert.Equal(["a sword", "a shield"], Host.Echoes);
        Run("inv = %gmcp.Char.Items.List;#say @inv.location");
        Assert.Equal("inv", Host.Echoes.Last());
        Assert.Equal("", EvalText("%gmcp.Char.Nothing.here"));
    }

    [Fact]
    public void The_whole_table_and_parent_packages_include_every_package()
    {
        Host.GmcpValues["Char.Vitals"] = "{\"hp\":1}";
        Host.GmcpValues["Char.Status"] = "{\"level\":5}";
        Host.GmcpValues["Char"] = "{\"name\":\"Bob\"}";
        Assert.Equal("1 5 Bob", EchoOf("#say %gmcp.Char.Vitals.hp %gmcp.Char.Status.level %gmcp.Char.name"));
        Assert.Equal("Bob", EvalText("%db(%gmcp.char, name)"));
        Assert.Contains("Vitals", EvalText("%dbkeys(%gmcp.Char)"));
        Assert.Contains("Char", EvalText("%dbkeys(%gmcp)"));
    }

    [Fact]
    public void Gmcp_triggers_see_cmuds_module_package_message_data_and_olddata()
    {
        Host.GmcpValues["Char.Items.List"] = "{\"location\":\"inv\",\"items\":[{\"id\":\"7\"}]}";
        var ctx = TriggerContext("{\"items\":[{\"id\":\"7\"}]}", "Char", "Items", "List",
            "{\"location\":\"inv\",\"items\":[{\"id\":\"7\"}]}", "{\"location\":\"inv\",\"items\":[]}");
        Run("#say %gmcp.module|%gmcp.package|%gmcp.message|%gmcp.data.location|%item(%gmcp.data.items, 1).id|%numitems(%gmcp.olddata.items)|%0", ctx);
        Assert.Equal("Char|Items|List|inv|7|0|{\"items\":[{\"id\":\"7\"}]}", Host.Echoes.Single());
        // The data is still there under its package path.
        Run("#say %gmcp.Char.Items.List.location", ctx);
        Assert.Equal("inv", Host.Echoes.Last());
        // Outside a GMCP trigger the variables do not exist.
        Assert.Equal("", EvalText("%gmcp.module"));
    }

    [Fact]
    public void Json_in_a_trigger_can_also_be_parsed_from_percent_zero()
    {
        var ctx = TriggerContext("{\"hp\":42}", "Char", "", "Vitals", "{\"hp\":42}", "");
        Run("$v = %json(%0);#say $v.hp", ctx);
        Assert.Equal("42", Host.Echoes.Single());
    }

    [Fact]
    public void Invalid_json_goes_to_gmcp_errors_only()
    {
        Host.GmcpValues["Room.Info"] = "{broken";
        Assert.Equal("{broken", EvalText("%gmcp_errors.room.info"));
        Assert.Equal("", EvalText("%gmcp.Room.Info"));
    }

    [Fact]
    public void Sendgmcp_handles_core_supports_lists()
    {
        Run("#SENDGMCP Core.Supports.Add {IRE.Rift 1|IRE.Composer 1}");
        Assert.Equal(("Core.Supports.Add", "[\"IRE.Rift 1\",\"IRE.Composer 1\"]"), Host.Gmcp.Last());
        Run("#SENDGMCP Core.Supports.Remove {Group}");
        // A single name is a string here; the session sends it as a one-element array (ClientSession.SendGmcp).
        Assert.Equal(("Core.Supports.Remove", "\"Group\""), Host.Gmcp.Last());
        Run("#GMCP {request room}");
        Assert.Equal(("request room", (string?)null), Host.Gmcp.Last());
    }

    [Fact]
    public void Gmcp_triggers_are_defined_with_the_gmcp_type_and_the_prompt_or_newline_option()
    {
        Run("#TRIGGER {^Char\\.Vitals} {x} \"\" {gmcp|prompt|nocr}");
        var t = Profile.All<AzMud.Core.Model.Trigger>().Single();
        Assert.Equal(AzMud.Core.Model.TriggerConditionType.Gmcp, t.TriggerType);
        Assert.True(t.Has(AzMud.Core.Model.TriggerFlags.OnPrompt));
        Assert.False(t.Has(AzMud.Core.Model.TriggerFlags.OnLine));
    }
}
