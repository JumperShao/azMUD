using AzMud.Client.Gmcp;
using AzMud.Client.Mxp;

namespace AzMud.Client.Tests.Gmcp;

public class GmcpStoreTests
{
    [Fact]
    public void Partial_updates_are_merged_into_the_package_as_cmud_does()
    {
        var store = new GmcpStore();
        store.Apply("Char.Vitals", """{"hp":"100","maxhp":"100","mp":"50"}""");
        var u = store.Apply("Char.Vitals", """{"hp":"90"}""");

        Assert.Equal("90", store.GetText("char.vitals.hp"));
        Assert.Equal("100", store.GetText("Char.Vitals.maxhp")); // kept: the server only sends what changed
        Assert.Equal(100, store.GetNumber("char.vitals.maxhp"));
        Assert.Equal("""{"hp":"100","maxhp":"100","mp":"50"}""", u.OldJson);
        Assert.Equal("""{"hp":"90","maxhp":"100","mp":"50"}""", u.MergedJson);
        Assert.Equal(u.MergedJson, store.Data["Char.Vitals"]);
    }

    [Fact]
    public void Package_names_are_case_insensitive_and_keep_the_first_casing()
    {
        var store = new GmcpStore();
        store.Apply("char.vitals", """{"hp":10}""");
        store.Apply("Char.Vitals", """{"mana":20}""");

        var info = Assert.Single(store.Packages);
        Assert.Equal("char.vitals", info.Package);
        Assert.Equal(2, info.Count);
        Assert.Equal(["char.vitals"], store.Data.Keys);
        Assert.True(store.Data.ContainsKey("CHAR.VITALS"));
        Assert.Equal(10, store.GetNumber("CHAR.Vitals.hp"));
        Assert.Equal(20, store.GetNumber("char.VITALS.mana"));
        Assert.Equal("""{"hp":10,"mana":20}""", store.Root["CHAR"]!["vitals"]!.ToJsonString());
    }

    [Fact]
    public void Non_objects_replace_and_nested_values_are_replaced_whole()
    {
        var store = new GmcpStore();
        store.Apply("Room.Info", """{"num":1,"exits":{"n":2,"s":3}}""");
        store.Apply("Room.Info", """{"num":2,"exits":{"s":1}}""");
        // Top-level merge: the new exits object replaces the old one (cMUD 3.23a no longer merges recursively).
        Assert.Equal("""{"s":1}""", store.Get("room.info.exits")!.ToJsonString());

        store.Apply("Room.WrongDir", "\"ne\"");
        Assert.Equal("ne", store.GetText("Room.WrongDir"));
        store.Apply("Room.WrongDir", "\"sw\"");
        Assert.Equal("sw", store.GetText("Room.WrongDir"));

        store.Apply("Char.Items.List", """{"location":"inv","items":[{"id":"1","name":"a sword"},{"id":"2","name":"a shield"}]}""");
        Assert.Equal("a shield", store.GetText("char.items.list.items.1.name"));
        store.Apply("Char.Items.List", """{"items":[]}""");
        Assert.Equal("[]", store.Get("char.items.list.items")!.ToJsonString());
        Assert.Equal("inv", store.GetText("char.items.list.location"));
    }

    [Fact]
    public void Merging_can_be_switched_off()
    {
        var store = new GmcpStore { Merge = false };
        store.Apply("Char.Status", """{"level":1,"race":"elf"}""");
        store.Apply("Char.Status", """{"level":2}""");
        Assert.Equal("""{"level":2}""", store.Data["Char.Status"]);
    }

    [Fact]
    public void Invalid_json_is_kept_as_an_error_and_leaves_the_tree_alone()
    {
        var store = new GmcpStore();
        store.Apply("Char.Name", """{"name":"Bob"}""");
        var u = store.Apply("Char.Name", "{name: Bob");

        Assert.False(u.IsValidJson);
        Assert.Equal("{name: Bob", store.Errors["char.name"]);
        Assert.Equal("{name: Bob", store.Data["Char.Name"]);
        Assert.Equal("Bob", store.GetText("Char.Name.name"));
        Assert.True(store.Packages.Single().IsError);

        store.Apply("Char.Name", """{"name":"Rob"}""");
        Assert.Empty(store.Errors);
    }

    [Fact]
    public void Messages_without_data_json_null_and_sub_packages()
    {
        var store = new GmcpStore();
        store.Apply("Core.Goodbye", null);
        Assert.Equal("", store.Data["Core.Goodbye"]);
        store.Apply("Char.Vitals", """{"hp":1}""");
        store.Apply("Char", """{"name":"Bob"}""");
        Assert.Equal(1, store.GetNumber("char.vitals.hp"));
        Assert.Equal("Bob", store.GetText("char.name"));
        store.Apply("Char.Extra", "null");
        Assert.Null(store.Get("char.extra"));
        Assert.Equal("null", store.Data["Char.Extra"]);
    }

    [Fact]
    public void Updates_report_module_sub_package_and_message()
    {
        var store = new GmcpStore();
        GmcpUpdate? seen = null;
        store.Updated += u => seen = u;
        store.Apply("Char.Items.List", "{}");
        Assert.Equal(("Char", "Items", "List"), (seen!.Value.Module, seen.Value.SubPackage, seen.Value.Message));
        var room = store.Apply("room.info", "{}");
        Assert.Equal(("room", "", "info"), (room.Module, room.SubPackage, room.Message));
        store.Clear();
        Assert.Empty(store.Data);
        Assert.Empty(store.Packages);
    }

    [Fact]
    public void Names_helpers()
    {
        Assert.True(GmcpNames.IsWithin("Char.Vitals", "char"));
        Assert.True(GmcpNames.IsWithin("char.items.list", "Char.Items"));
        Assert.False(GmcpNames.IsWithin("Charm.Foo", "Char"));
        Assert.True(GmcpNames.Equal(" room.info", "Room.Info"));
    }
}

public class GmcpModulesTests
{
    [Fact]
    public void Merge_adds_replaces_versions_and_removes_by_name()
    {
        var list = GmcpModules.Merge(["Char 1", "Room 1", "Group 1"], ["IRE.Composer 1", "room 2", "Char.Skills"], ["group 1"]);
        Assert.Equal(["Char 1", "room 2", "IRE.Composer 1", "Char.Skills 1"], list);
        Assert.Equal(("Char.Skills", "1"), GmcpModules.Parse("Char.Skills 1"));
        Assert.Equal(("Char.Skills", null), GmcpModules.Parse("Char.Skills"));
        Assert.True(GmcpModules.Covers(["Char 1"], "char.vitals"));
        Assert.False(GmcpModules.Covers(["Char.Items 1"], "Char.Vitals"));
    }

    [Fact]
    public void The_default_list_is_the_standard_packages_only()
    {
        Assert.DoesNotContain(GmcpModules.Standard, m => m.StartsWith("IRE", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("Char 1", GmcpModules.Standard);
        Assert.Contains("Room 1", GmcpModules.Standard);
        Assert.Contains("Client.Media 1", GmcpModules.Standard);
    }
}

public class GmcpSettingsTests
{
    [Fact]
    public void Settings_round_trip_through_profile_options_and_defaults_are_not_stored()
    {
        var options = new Dictionary<string, string>();
        new GmcpSettings().Save(options);
        Assert.Empty(options);

        var s = new GmcpSettings
        {
            AddModules = ["IRE.Composer 1"], RemoveModules = ["Group"], Merge = false, ChannelWindow = "Chat {channel}",
            VitalsGauges = true, Gauges = [new GmcpGaugeBinding("HP", "char.vitals.hp", "char.maxstats.maxhp")], PingSeconds = 30,
            Media = false, Enabled = false,
        };
        s.Save(options);
        var back = GmcpSettings.Load(options);
        Assert.Equal(["IRE.Composer 1"], back.AddModules);
        Assert.Equal(["Group"], back.RemoveModules);
        Assert.False(back.Merge);
        Assert.False(back.Enabled);
        Assert.False(back.Media);
        Assert.Equal("Chat {channel}", back.ChannelWindow);
        Assert.True(back.VitalsGauges);
        Assert.Equal(30, back.PingSeconds);
        Assert.Equal(new GmcpGaugeBinding("HP", "char.vitals.hp", "char.maxstats.maxhp"), Assert.Single(back.Gauges));
        Assert.DoesNotContain("Group 1", back.Modules);
        Assert.Contains("IRE.Composer 1", back.Modules);
    }

    [Fact]
    public void Gauge_bindings_parse()
    {
        Assert.Equal(new GmcpGaugeBinding("Mana", "char.vitals.mana", null), GmcpGaugeBinding.Parse("Mana = char.vitals.mana"));
        Assert.Null(GmcpGaugeBinding.Parse("no equals sign"));
        Assert.Equal("gmcp:HP", GmcpGaugeBinding.Parse("HP=a.b/c.d")!.Id);
    }
}

public class GmcpMediaTests
{
    [Fact]
    public void Client_media_play_uses_the_default_url_and_the_standard_defaults()
    {
        var media = new GmcpMedia();
        Assert.Empty(media.Translate("Client.Media.Default", """{"url":"https://example.com/media/"}"""));
        var play = Assert.Single(media.Translate("client.media.play", """{"name":"weather/rain.mp3"}"""));
        Assert.Equal(new MediaRequest(MediaKind.Sound, "weather/rain.mp3", 50, 1, 50, true, null, "https://example.com/media/"), play);

        var music = Assert.Single(media.Translate("Client.Media.Play",
            """{"name":"theme.mp3","type":"music","volume":25,"loops":-1,"priority":60,"continue":false,"url":"https://x/"}"""));
        Assert.Equal(new MediaRequest(MediaKind.Music, "theme.mp3", 25, -1, 60, false, null, "https://x/"), music);

        media.Translate("Client.Media.Load", """{"name":"bell.wav","url":"https://bells/"}""");
        Assert.Equal("https://bells/", Assert.Single(media.Translate("Client.Media.Play", """{"name":"bell.wav"}""")).Url);
        Assert.Empty(media.Translate("Client.Media.Play", """{"name":"clip.mp4","type":"video"}"""));
    }

    [Fact]
    public void Client_media_stop_stops_the_named_channel_or_both()
    {
        var media = new GmcpMedia();
        Assert.Equal([MediaKind.Sound, MediaKind.Music], media.Translate("Client.Media.Stop", null).Select(r => r.Kind));
        Assert.All(media.Translate("Client.Media.Stop", "{}"), r => Assert.True(r.IsStop));
        Assert.Equal(MediaKind.Music, Assert.Single(media.Translate("Client.Media.Stop", """{"type":"music"}""")).Kind);
        Assert.Empty(media.Translate("Char.Vitals", "{}"));
        Assert.Empty(media.Translate("Client.Media.Play", "not json"));
    }
}
