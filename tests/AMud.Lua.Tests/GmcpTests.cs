namespace AMud.Lua.Tests;

public sealed class GmcpTests : LuaTestBase
{
    [Fact]
    public void Gmcp_table_is_populated_from_host_data()
    {
        Host.Gmcp["Char.Vitals"] = "{\"hp\": 90, \"maxhp\": 100, \"string\": \"H:90\"}";
        Host.Gmcp["Room.Info"] = "{\"num\": 1234, \"exits\": {\"n\": 1235}}";
        Assert.Equal(90L, Run("return gmcp.Char.Vitals.hp"));
        Assert.Equal(1235L, Run("return gmcp.Room.Info.exits.n"));
    }

    [Fact]
    public void Gmcp_table_updates_when_data_changes()
    {
        Host.Gmcp["Char.Vitals"] = "{\"hp\": 90}";
        Run("keep = gmcp.Char");
        Host.Gmcp["Char.Vitals"] = "{\"hp\": 50}";
        Assert.Equal(50L, Run("return gmcp.Char.Vitals.hp"));
        Assert.Equal(true, Run("return keep == gmcp.Char"));
    }

    [Fact]
    public void Parent_packages_keep_their_children()
    {
        Host.Gmcp["Char.Vitals"] = "{\"hp\": 90}";
        Host.Gmcp["Char"] = "{\"name\": \"Bob\"}";
        Assert.Equal("Bob|90", Run("return gmcp.Char.name .. '|' .. gmcp.Char.Vitals.hp"));
        Host.Gmcp["Char"] = "{\"name\": \"Robert\"}";
        Assert.Equal("Robert|90", Run("return gmcp.Char.name .. '|' .. gmcp.Char.Vitals.hp"));
    }

    [Fact]
    public void Non_json_payloads_are_kept_as_strings_and_removed_packages_disappear()
    {
        Host.Gmcp["Core.Goodbye"] = "not json";
        Assert.Equal("not json", Run("return gmcp.Core.Goodbye"));
        Host.Gmcp.Remove("Core.Goodbye");
        Assert.Equal(true, Run("return gmcp.Core.Goodbye == nil"));
    }

    [Fact]
    public void Sendgmcp_encodes_tables_and_passes_strings_verbatim()
    {
        Run("""
            amud.sendgmcp('Core.Supports.Set', {'Char 1', 'Room 1'})
            amud.gmcp.send('Char.Skills.Get', {group = 'elemancy', name = 'firelash'})
            amud.sendgmcp('Core.Hello', '{"client":"aMUD"}')
            amud.sendgmcp('Char.Items.Inv')
            """);
        Assert.Equal(("Core.Supports.Set", "[\"Char 1\",\"Room 1\"]"), Host.GmcpSent[0]);
        Assert.Equal("Char.Skills.Get", Host.GmcpSent[1].Package);
        Assert.Contains("\"group\":\"elemancy\"", Host.GmcpSent[1].Json);
        Assert.Equal(("Core.Hello", "{\"client\":\"aMUD\"}"), Host.GmcpSent[2]);
        Assert.Equal(("Char.Items.Inv", (string?)null), Host.GmcpSent[3]);
    }

    [Fact]
    public void Ongmcp_callbacks_receive_decoded_data()
    {
        Run("seen = {} amud.ongmcp('Char', function(data, package) seen[#seen+1] = package .. '=' .. tostring(data.hp or data.name) end)");
        Host.ReceiveGmcp("Char.Vitals", "{\"hp\": 42}");
        Host.ReceiveGmcp("Room.Info", "{\"num\": 1}");
        Host.ReceiveGmcp("Char.Name", "{\"name\": \"Bob\"}");
        Assert.Equal("Char.Vitals=42,Char.Name=Bob", Run("return table.concat(seen, ',')"));
    }

    [Fact]
    public void Gmcp_events_can_also_be_handled_with_amud_on()
    {
        Run("hp = nil amud.on('gmcp.Char.Vitals', function(package, json) hp = gmcp.Char.Vitals.hp end)");
        Host.ReceiveGmcp("Char.Vitals", "{\"hp\": 77}");
        Assert.Equal(77L, Run("return hp"));
        Assert.Equal(77L, Run("return amud.gmcp.get('Char.Vitals').hp"));
    }
}
