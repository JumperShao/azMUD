namespace AzMud.Lua.Tests;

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
            azmud.sendgmcp('Core.Supports.Set', {'Char 1', 'Room 1'})
            azmud.gmcp.send('Char.Skills.Get', {group = 'elemancy', name = 'firelash'})
            azmud.sendgmcp('Core.Hello', '{"client":"azMUD"}')
            azmud.sendgmcp('Char.Items.Inv')
            """);
        Assert.Equal(("Core.Supports.Set", "[\"Char 1\",\"Room 1\"]"), Host.GmcpSent[0]);
        Assert.Equal("Char.Skills.Get", Host.GmcpSent[1].Package);
        Assert.Contains("\"group\":\"elemancy\"", Host.GmcpSent[1].Json);
        Assert.Equal(("Core.Hello", "{\"client\":\"azMUD\"}"), Host.GmcpSent[2]);
        Assert.Equal(("Char.Items.Inv", (string?)null), Host.GmcpSent[3]);
    }

    [Fact]
    public void Ongmcp_callbacks_receive_decoded_data()
    {
        Run("seen = {} azmud.ongmcp('Char', function(data, package) seen[#seen+1] = package .. '=' .. tostring(data.hp or data.name) end)");
        Host.ReceiveGmcp("Char.Vitals", "{\"hp\": 42}");
        Host.ReceiveGmcp("Room.Info", "{\"num\": 1}");
        Host.ReceiveGmcp("Char.Name", "{\"name\": \"Bob\"}");
        Assert.Equal("Char.Vitals=42,Char.Name=Bob", Run("return table.concat(seen, ',')"));
    }

    [Fact]
    public void Gmcp_events_can_also_be_handled_with_azmud_on()
    {
        Run("hp = nil azmud.on('gmcp.Char.Vitals', function(package, json) hp = gmcp.Char.Vitals.hp end)");
        Host.ReceiveGmcp("Char.Vitals", "{\"hp\": 77}");
        Assert.Equal(77L, Run("return hp"));
        Assert.Equal(77L, Run("return azmud.gmcp.get('Char.Vitals').hp"));
    }

    [Fact]
    public void Package_names_are_case_insensitive_in_the_gmcp_table()
    {
        Host.Gmcp["char.vitals"] = "{\"hp\": 90}";            // Aardwolf's lowercase
        Host.Gmcp["Room.Info"] = "{\"num\": 5, \"exits\": {\"n\": 6}}"; // IRE's capitals
        Assert.Equal(90L, Run("return gmcp.Char.Vitals.hp"));
        Assert.Equal(90L, Run("return gmcp.char.vitals.hp"));
        Assert.Equal(90L, Run("return gmcp.CHAR.VITALS.hp"));
        Assert.Equal(6L, Run("return gmcp.room.info.exits.n"));
        Assert.Equal(5L, Run("return azmud.gmcp.get('ROOM.INFO').num"));
        // The table keeps the server's casing, so pairs() shows one entry.
        Assert.Equal("char", Run("for k in pairs(gmcp) do if k:lower() == 'char' then return k end end"));
        Host.Gmcp["Char.Status"] = "{\"level\": 3}";          // a later message in the other casing joins the same table
        Assert.Equal(3L, Run("return gmcp.char.Status.level"));
        Assert.Equal(1L, Run("local n = 0 for k in pairs(gmcp) do if k:lower() == 'char' then n = n + 1 end end return n"));
    }

    [Fact]
    public void Supports_can_be_listed_and_changed()
    {
        Assert.Equal("Char 1,Room 1", Run("return table.concat(azmud.gmcp.supports(), ',')"));
        Run("azmud.gmcp.add('IRE.Rift 1', {'External.Discord 1'})");
        Assert.Equal(("Core.Supports.Add", "[\"IRE.Rift 1\",\"External.Discord 1\"]"), Host.GmcpSent[^1]);
        Run("azmud.gmcp.remove('Group')");
        Assert.Equal(("Core.Supports.Remove", "[\"Group\"]"), Host.GmcpSent[^1]);
    }
}
