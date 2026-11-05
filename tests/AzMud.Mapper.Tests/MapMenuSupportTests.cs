using AzMud.Mapper.Editing;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using AzMud.Mapper.UI;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;

namespace AzMud.Mapper.Tests;

/// <summary>
/// The mapper core behind the map panel's cMUD menus: writing the map's <c>.ini</c> (Map Properties, the grid options, the
/// recall and start locations), Delete Zone, the mapper configuration text (Config › Import/Export) and the view's Snap to
/// Grid and Drag to Select rooms.
/// </summary>
public sealed class MapMenuSupportTests
{
    private static Task Ui(Action action) => HeadlessRenderApp.Session.Dispatch(action, CancellationToken.None);

    // ------------------------------------------------------------------ the map's .ini

    [Fact]
    public void Ini_update_replaces_keys_in_place_and_keeps_everything_else()
    {
        const string text = "; my map\r\n[Options]\r\nShowGrid=0\r\nMystery=7\r\n\r\n[Colors]\r\nColor=15847864\r\n";
        var updated = MapPreferences.UpdateIni(text, new Dictionary<string, string>
        {
            ["Options.ShowGrid"] = "1",
            ["Options.Snap"] = "0",
            ["Startup.StartRoom"] = "5",
        });
        Assert.Equal("; my map\r\n[Options]\r\nShowGrid=1\r\nMystery=7\r\nSnap=0\r\n\r\n[Colors]\r\nColor=15847864\r\n\r\n[Startup]\r\nStartRoom=5\r\n", updated);
        var p = MapPreferences.Parse(updated);
        Assert.True(p.ShowGrid);
        Assert.False(p.Snap);
        Assert.Equal(5, p.StartRoom);
        Assert.Equal("7", p.Raw["Options.Mystery"]);
        Assert.Equal("[Options]\r\nShowGrid=1\r\n", MapPreferences.UpdateIni("", new Dictionary<string, string> { ["Options.ShowGrid"] = "1" }));
    }

    [Fact]
    public void New_preferences_parse_with_cMUDs_defaults()
    {
        var defaults = new MapPreferences();
        Assert.True(defaults.Snap);
        Assert.True(defaults.DragSelect);
        Assert.False(defaults.DoStart);
        var p = MapPreferences.Parse("[Options]\r\nSnap=0\r\nDragSelect=0\r\n[Startup]\r\nStartRoom=3\r\nDoStart=1\r\nRecallRoom=4\r\n");
        Assert.False(p.Snap);
        Assert.False(p.DragSelect);
        Assert.True(p.DoStart);
        Assert.Equal((3, 4), (p.StartRoom, p.RecallRoom));
        Assert.Equal(p.IniValues().Count, new MapPreferences().IniValues().Count);
        Assert.Empty(p.Clone().ChangesFrom(p));
    }

    [Fact]
    public void Saving_preferences_writes_only_the_changed_keys_next_to_the_map_and_applies_them()
    {
        var path = TestMaps.Grid();
        var ini = Path.ChangeExtension(path, ".ini");
        File.WriteAllText(ini, "[Options]\r\nLookCommand=l\r\nKeepMe=1\r\n");
        var map = MapService.Open(path);
        Assert.Equal("l", map.LookCommand);
        Assert.Equal(-1, map.StartRoomId);

        var p = map.Preferences.Clone();
        p.ShowRoomNum = true;
        p.StartRoom = 5;
        p.DoStart = true;
        p.RecallRoom = 2;
        map.SavePreferences(p);
        Assert.Same(p, map.Preferences);
        Assert.Equal(5, map.StartRoomId);
        Assert.Equal(2, map.RecallRoomId);

        var text = File.ReadAllText(ini);
        Assert.Contains("ShowRoomNum=1", text);
        Assert.Contains("KeepMe=1", text);
        Assert.Contains("LookCommand=l", text);
        Assert.Contains("[Startup]", text);
        Assert.DoesNotContain("[Colors]", text); // unchanged colours are not written: the map keeps following the theme
        Assert.DoesNotContain("FillBelow", text);

        var reopened = MapService.Open(path);
        Assert.True(reopened.Preferences.ShowRoomNum);
        Assert.Equal(5, reopened.StartRoomId);
        Assert.Equal(2, reopened.RecallRoomId);

        // Clear start location: DoStart off; recall still goes to the recall room.
        var cleared = reopened.Preferences.Clone();
        cleared.StartRoom = 0;
        cleared.DoStart = false;
        reopened.SavePreferences(cleared);
        Assert.Equal(-1, MapService.Open(path).StartRoomId);
        Assert.Equal(2, MapService.Open(path).RecallRoomId);
    }

    // ------------------------------------------------------------------ Delete Zone

    [Fact]
    public void Delete_zone_removes_its_rooms_and_labels_reparents_children_and_undoes_in_one_step()
    {
        var db = MapDatabase.Load(TestMaps.Grid());
        var editor = new MapEditor(db);
        var tower = db.Zones.Get(2)!;
        var child = editor.AddZone("Tower Cellar", tower.Id);
        var label = editor.AddLabel(tower.Id, 0, -120, 0, "Top");
        var portal = editor.SetPortal("fly tower", 10, zoneId: tower.Id);
        var portalExit = db.ExitsFrom(6).Single(x => x.ToId == 10);

        Assert.True(editor.DeleteZone(tower.Id));
        Assert.Null(db.Zones.Get(tower.Id));
        Assert.Null(db.GetRoom(10));
        Assert.Null(db.Labels.Get(label.Id));
        Assert.Equal(-1, db.Zones.Get(child.Id)!.ParentId);
        Assert.Equal(-1, portal.ZoneId);
        Assert.True(db.Exits.Get(portalExit.Id)!.IsStub); // the link into it became an unexplored exit
        Assert.Equal(9, db.Rooms.Count(r => !r.IsDeleted));
        Assert.Equal("Delete zone", editor.UndoDescription);

        editor.Undo();
        Assert.NotNull(db.Zones.Get(tower.Id));
        Assert.NotNull(db.GetRoom(10));
        Assert.NotNull(db.Labels.Get(label.Id));
        Assert.Equal(tower.Id, db.Zones.Get(child.Id)!.ParentId);
        Assert.Equal(10, db.Exits.Get(portalExit.Id)!.ToId);
        Assert.False(editor.DeleteZone(999));
    }

    // ------------------------------------------------------------------ mapper configuration text

    [Fact]
    public void Mapper_configuration_round_trips_through_its_text_form()
    {
        var s = new MapperSettings
        {
            CaptureMethod = RoomCaptureMethod.Text,
            NameColor = "bold yellow",
            NamePattern = @"^\[(.+)\]$",
            CaptureDescription = false,
            PromptChar = ">",
            FailurePatterns = ["You can't go that way.", "Ouch!"],
            WalkMode = AzMud.Mapper.Walking.WalkMode.Slow,
            SlowWalkTimeoutMs = 2500,
        };
        var text = s.ToConfigText();
        Assert.Contains("[Mapper]", text);
        Assert.Contains("capture=Text", text);
        Assert.Contains("failure=Ouch!", text);

        var back = MapperSettings.FromConfigText(text)!;
        Assert.Equal(RoomCaptureMethod.Text, back.CaptureMethod);
        Assert.Equal("bold yellow", back.NameColor);
        Assert.Equal(@"^\[(.+)\]$", back.NamePattern);
        Assert.False(back.CaptureDescription);
        Assert.Equal(">", back.PromptChar);
        Assert.Equal(["You can't go that way.", "Ouch!"], back.FailurePatterns);
        Assert.Equal(AzMud.Mapper.Walking.WalkMode.Slow, back.WalkMode);
        Assert.Equal(2500, back.SlowWalkTimeoutMs);
    }

    [Fact]
    public void Mapper_configuration_text_overrides_only_the_keys_it_has()
    {
        var baseline = new MapperSettings { NameColor = "#FFFF00", FailurePatterns = ["Alas"] };
        var partial = MapperSettings.FromConfigText("[Mapper]\r\ncapture.desc=0\r\n", baseline)!;
        Assert.False(partial.CaptureDescription);
        Assert.Equal("#FFFF00", partial.NameColor);
        Assert.Equal(["Alas"], partial.FailurePatterns);

        // Profile option keys (azmud.mapper.*) are accepted in any section; other sections are ignored.
        var prefixed = MapperSettings.FromConfigText("[Options]\r\nShowGrid=1\r\nazmud.mapper.capture=Gmcp\r\n")!;
        Assert.Equal(RoomCaptureMethod.Gmcp, prefixed.CaptureMethod);
        Assert.Null(MapperSettings.FromConfigText("[Options]\r\nShowGrid=1\r\n"));
        Assert.Null(MapperSettings.FromConfigText(""));
    }

    // ------------------------------------------------------------------ Snap to Grid, Drag to Select rooms

    [Fact]
    public void Snap_to_grid_off_places_rooms_where_they_are_put()
    {
        var db = MapDatabase.Load(TestMaps.Grid());
        var vm = new MapViewModel { Database = db, FollowCurrentRoom = false, Editor = new MapEditor(db), EditMode = true };
        vm.ShowZone(1);
        Assert.Equal((120, 240), vm.Snap(new Point(130, 250)));
        vm.SnapToGrid = false;
        Assert.Equal((130, 250), vm.Snap(new Point(130.4, 249.6)));
        Assert.Equal((131, 250), vm.SnapBend(new Point(130.6, 250)));
        var room = vm.CreateRoomAt(new Point(1001, 999))!;
        Assert.Equal((1001, 999), (room.X, room.Y));
    }

    [Fact]
    public Task Drag_to_select_off_scrolls_the_map_instead_of_drawing_a_selection_box() => Ui(() =>
    {
        var db = MapDatabase.Load(TestMaps.Grid());
        var vm = new MapViewModel { Database = db, FollowCurrentRoom = false, Editor = new MapEditor(db), EditMode = true, DragSelect = false };
        vm.ShowZone(1);
        vm.Scale = 0.1;
        vm.Center = new Point(240, 240);
        var window = new Window { Width = 200, Height = 200, Content = new MapView { ViewModel = vm } };
        window.Show();
        window.MouseDown(new Point(60, 60), MouseButton.Left);
        window.MouseMove(new Point(100, 70));
        window.MouseMove(new Point(140, 82));
        window.MouseUp(new Point(140, 82), MouseButton.Left);
        Assert.Empty(vm.SelectedRoomIds);
        Assert.Equal(240 - 800, vm.Center.X, 3);

        // On (the default): the same drag selects the top row (started elsewhere, so it is not taken for a double-click).
        vm.DragSelect = true;
        vm.Center = new Point(240, 240);
        window.MouseDown(new Point(50, 50), MouseButton.Left);
        window.MouseMove(new Point(100, 70));
        window.MouseMove(new Point(140, 82));
        window.MouseUp(new Point(140, 82), MouseButton.Left);
        Assert.Equal([1, 2, 3], vm.SelectedRoomIds.Order());
        window.Close();
    });
    [Fact]
    public Task Dragging_a_room_always_moves_it_and_dragging_a_stub_links_it() => Ui(() =>
    {
        var db = MapDatabase.Load(TestMaps.Grid());
        var editor = new MapEditor(db);
        var vm = new MapViewModel { Database = db, FollowCurrentRoom = false, Editor = editor, EditMode = true };
        vm.ShowZone(1);
        vm.Scale = 0.1;
        vm.Center = new Point(240, 240);
        var stub = editor.AddStub(3, MapDir.East);
        var target = vm.CreateRoomAt(new Point(960, 0))!;
        var window = new Window { Width = 200, Height = 200, Content = new MapView { ViewModel = vm } };
        window.Show();
        Point View(Point map) => new((map.X - 240) * 0.1 + 100, (map.Y - 240) * 0.1 + 100);
        void DragFrom(Point from, Point to)
        {
            window.MouseDown(from, MouseButton.Left);
            window.MouseMove(from + (to - from) / 2);
            window.MouseMove(to);
            window.MouseUp(to, MouseButton.Left);
        }

        // From room 5's east edge band (where azMUD used to start a link): a move.
        var links = db.Exits.Count;
        DragFrom(new Point(105, 100), new Point(165, 160));
        Assert.NotEqual((240, 240), (db.GetRoom(5)!.X, db.GetRoom(5)!.Y));
        Assert.Equal(links, db.Exits.Count);

        // From the stub: room 3 is linked east to the room it is dropped on.
        var stubLine = vm.Geometry!.GetLevel(0)!.Links.Single(l => l.IsStub && l.Exit.Id == stub.Id);
        var mid = new Point((stubLine.Points[0].X + stubLine.Points[^1].X) / 2, (stubLine.Points[0].Y + stubLine.Points[^1].Y) / 2);
        DragFrom(View(mid), View(new Point(target.X, target.Y)));
        var east = db.ExitsFrom(3).Single(x => x.Direction == MapDir.East);
        Assert.Equal((target.Id, false), (east.ToId, east.IsStub));
        window.Close();
    });
    [Fact]
    public void Follow_mode_scrolls_only_when_the_current_room_is_not_fully_visible()
    {
        var db = MapDatabase.Load(TestMaps.Grid());
        var editor = new MapEditor(db);
        var vm = new MapViewModel { Database = db, Editor = editor };
        vm.ShowZone(1);
        vm.Scale = 0.1;
        vm.Center = new Point(240, 240);
        vm.ViewportSize = new Size(200, 200);
        var far = editor.AddRoom(1, 2400, 240, 0, "Far", "");
        var edge = editor.AddRoom(1, 1200, 240, 0, "Edge", ""); // its box straddles the right edge (x 196)

        vm.CurrentRoomId = 1; // visible: the view stays
        Assert.Equal(new Point(240, 240), vm.Center);
        vm.CurrentRoomId = 9;
        Assert.Equal(new Point(240, 240), vm.Center);
        vm.CurrentRoomId = edge.Id; // partly off-screen: centred
        Assert.Equal(1200, vm.Center.X, 0);
        vm.CurrentRoomId = 5; // off-screen again (the view is now around x 1200)
        Assert.Equal(240, vm.Center.X, 0);
        vm.CurrentRoomId = far.Id;
        Assert.Equal(2400, vm.Center.X, 0);
    }
    [Fact]
    public void A_move_into_another_zone_follows_and_a_move_ends_browsing()
    {
        var db = MapDatabase.Load(TestMaps.Grid());
        var editor = new MapEditor(db);
        var vm = new MapViewModel { Database = db, Editor = editor };
        vm.ShowZone(1);
        vm.ViewportSize = new Size(200, 200);
        var other = editor.AddZone("Elsewhere");
        var there = editor.AddRoom(other.Id, 0, 0, 0, "There", "");
        vm.CurrentRoomId = 5;
        vm.CurrentRoomId = there.Id; // #TELEPORT, a portal: another zone
        Assert.Equal(other.Id, vm.ZoneId);

        vm.ShowZone(1); // browsing another zone (as the zone list does)
        vm.PauseFollow();
        vm.CurrentRoomId = there.Id; // no move: the view stays
        Assert.Equal(1, vm.ZoneId);
        vm.CurrentRoomId = 5;
        vm.CurrentRoomId = there.Id;
        Assert.Equal(other.Id, vm.ZoneId);
        Assert.False(vm.FollowPaused);
    }
}
