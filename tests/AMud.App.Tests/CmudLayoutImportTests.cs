using AMud.App.Docking;
using AMud.App.Tests.Support;
using AMud.Core.Model;
using Avalonia.Headless.XUnit;
using Dock.Model.Core;

namespace AMud.App.Tests;

/// <summary>cMUD's docking layout files (.xly, docs/formats/cmud-other-files.md §3) as aMUD layouts.</summary>
public class CmudLayoutImportTests
{
    /// <summary>The shape of references/aardwolf/aardwolf.xly (attributes cut down to the ones read).</summary>
    private const string Sample = """
        <?xml version="1.0"?>
        <Docking Version="8" FormPlacementInfo.Bounds="2;2;987;570">
          <Sites>
            <Site TypeId="0" Key="{D8}" HasMainItem="true">
              <Control TypeId="1" Key="{99}" ScreenRect="0;89;1920;1170" Caption="" Alignment="0">
                <Control TypeId="2" Key="{41}" ScreenRect="0;89;1920;264" Caption="" Alignment="2">
                  <Control TypeId="3" Key="{70}" ScreenRect="0;89;1028;264" Caption="" Alignment="0" CurrentTab="3">
                    <Control TypeId="0" Key="{69}" ScreenRect="0;110;1028;264" Caption="Clan" Alignment="0" />
                    <Control TypeId="0" Key="{59}" ScreenRect="0;110;1028;264" Caption="Ftalk" Alignment="0" />
                    <Control TypeId="0" Key="{8E}" ScreenRect="0;110;1028;264" Caption="Group" Alignment="0" />
                    <Control TypeId="0" Key="{B8}" ScreenRect="0;110;1028;264" Caption="Personal" Alignment="0" />
                  </Control>
                  <Control TypeId="0" Key="{DF}" ScreenRect="1032;89;1920;264" Caption="Helper" Alignment="3" />
                </Control>
                <Control TypeId="0" Key="{E6}" ScreenRect="0;268;1920;1170" Caption="Aardwolf" Alignment="0" />
              </Control>
            </Site>
            <Site TypeId="1" Key="{B85}" HasMainItem="true" FormBounds="1285;33;1899;471" FormState="0">
              <Control TypeId="0" Key="{AC}" ScreenRect="1293;63;1891;463" Caption="AardMap Map" Alignment="3" />
            </Site>
          </Sites>
          <Controls>
            <Control TypeId="0" Key="{79}" ScreenRect="944;274;1269;586" Caption="Status Window" Alignment="3" />
            <Control TypeId="0" Key="{25}" ScreenRect="910;393;1344;812" Caption="Editor" Alignment="0" />
          </Controls>
        </Docking>
        """;

    [Fact]
    public void Parse_MapsCmudWindowsToTools()
    {
        var state = CmudLayoutImport.Parse(Sample, "Aardwolf")!;
        Assert.NotNull(state);
        var root = state.Root!;
        // The session window under a row of channel tabs and the helper at the right of them.
        Assert.Equal(LayoutNode.SplitType, root.Type);
        Assert.Equal("vertical", root.Orientation);
        var top = root.Children![0];
        Assert.Equal("horizontal", top.Orientation);
        Assert.InRange(top.Proportion!.Value, 0.15, 0.17);
        var tabs = top.Children![0];
        Assert.Equal(["window:clan", "window:ftalk", "window:group", "window:personal"], tabs.Items!.Select(i => i.Id));
        Assert.Equal("Personal", tabs.Items![3].Name);
        Assert.Equal("window:personal", tabs.Active);
        Assert.Equal("window:helper", Assert.Single(top.Children[1].Items!).Id);
        Assert.Equal("right", top.Children[1].Alignment);
        Assert.Equal(LayoutNode.DocumentsType, root.Children![1].Type);
        // The map floated in its own window; the closed windows (Status Window, Editor) are not in the layout.
        var map = Assert.Single(state.Windows);
        Assert.Equal(ToolIds.Map, Assert.Single(map.Root!.Items!).Id);
        Assert.Equal(1285, map.Bounds.X);
        Assert.Equal(33, map.Bounds.Y);
        Assert.Equal(614, map.Bounds.Width);
        Assert.Equal(438, map.Bounds.Height);

        Assert.Null(CmudLayoutImport.Parse("<Docking/>", "Aardwolf"));
        Assert.Null(CmudLayoutImport.Parse("not xml", "Aardwolf"));
        // Without the session name the biggest docked window is the session's.
        Assert.Equal(LayoutNode.DocumentsType, CmudLayoutImport.Parse(Sample, null)!.Root!.Children![1].Type);
    }

    [AvaloniaFact]
    public void AnImportedLayout_CreatesTheWindowsInTheirPlaces()
    {
        using var dir = new TempDir();
        var path = dir.File("aardwolf.xly");
        File.WriteAllText(path, Sample);
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)));
        var profile = vm.Library.Add(new Profile { Name = "Aardwolf", Host = "aardmud.org", Port = 4000 });
        vm.ConnectTo(profile);
        Assert.True(vm.ApplyCmudLayout(path, profile));
        var layout = vm.Active.Layout;
        var personal = layout.WindowTool(vm.FindNamedWindow("Personal")!)!;
        var clan = layout.WindowTool(vm.FindNamedWindow("Clan")!)!;
        Assert.Same(clan.Owner, personal.Owner);
        Assert.Same(personal, ((IDock)personal.Owner!).ActiveDockable);
        Assert.Equal(Alignment.Right, ((Dock.Model.Controls.IToolDock)layout.WindowTool(vm.FindNamedWindow("Helper")!)!.Owner!).Alignment);
        Assert.True(layout.IsFloating(layout.Map));
        Assert.Equal(1285, layout.WindowOf(layout.Map)!.X);
        Assert.Null(vm.FindNamedWindow("Editor"));
        Assert.True(((MemoryLayoutStore)vm.Layouts).Saved.ContainsKey("Aardwolf")); // saved for the next connect
        vm.Dispose();
    }

    [Fact]
    public void TheRealAardwolfLayout_IsRead()
    {
        string? path = null;
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null && path is null; d = d.Parent)
        {
            var candidate = Path.Combine(d.FullName, "references", "aardwolf", "aardwolf.xly");
            if (File.Exists(candidate)) path = candidate;
        }
        Assert.SkipWhen(path is null, "references/aardwolf/aardwolf.xly is not present");
        var state = CmudLayoutImport.Read(path!, "Aardwolf")!;
        var ids = new List<string>();
        void Walk(LayoutNode? n)
        {
            if (n is null) return;
            ids.AddRange(n.Items?.Select(i => i.Id) ?? []);
            foreach (var c in n.Children ?? []) Walk(c);
        }
        Walk(state.Root);
        Assert.Contains(ToolIds.Output, ids);
        Assert.Contains("window:clan", ids);
        Assert.Contains("window:helper", ids);
        Assert.Equal(ToolIds.Map, Assert.Single(state.Windows).Root!.Items![0].Id);
    }

    [Fact]
    public void A_layout_with_every_window_floating_keeps_them_and_the_session_window()
    {
        // The shape of the user's 2021 Aardwolf.xly: nothing docked in the main form (HasMainItem="false").
        const string xml = """
            <?xml version="1.0"?>
            <Docking Version="8">
              <Sites>
                <Site TypeId="0" Key="{D8}" HasMainItem="false"><Controls /><Controls /><Controls /><Controls /></Site>
                <Site TypeId="1" Key="{E4}" HasMainItem="true" FormBounds="1845;357;2627;1022" FormState="0">
                  <Control TypeId="0" Key="{16}" ScreenRect="1853;388;2619;1014" Caption="Aardwolf Map" Alignment="0" />
                </Site>
                <Site TypeId="1" Key="{99}" HasMainItem="true" FormBounds="430;198;1455;398" FormState="0">
                  <Control TypeId="0" Key="{ED}" ScreenRect="438;229;1447;390" Caption="clantalk" Alignment="0" />
                </Site>
                <Site TypeId="1" Key="{2F}" HasMainItem="true" FormBounds="2242;1039;2860;1335" FormState="0">
                  <Control TypeId="0" Key="{0A}" ScreenRect="2250;1070;2852;1327" Caption="Room Properties" Alignment="0" />
                </Site>
              </Sites>
              <Controls><Control TypeId="0" Key="{79}" ScreenRect="1047;324;1372;633" Caption="Status Window" Alignment="0" /></Controls>
            </Docking>
            """;
        var state = CmudLayoutImport.Parse(xml, "Aardwolf")!;
        Assert.Equal(ToolIds.Output, Assert.Single(state.Root!.Items!).Id);
        Assert.Equal([ToolIds.Map, "window:clantalk"], state.Windows.Select(w => w.Root!.Items![0].Id)); // Room Properties is cMUD's own
        var chat = state.Windows[1].Bounds;
        Assert.Equal((430d, 198d, 1025d, 200d), ((double)chat.X, (double)chat.Y, (double)chat.Width, (double)chat.Height));
    }

    [Fact]
    public void TheReal2021AardwolfLayout_IsRead()
    {
        string? dir = null;
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null && dir is null; d = d.Parent)
        {
            var candidate = Path.Combine(d.FullName, "references", "new-cmud", "CMUD");
            if (Directory.Exists(candidate)) dir = candidate;
        }
        Assert.SkipWhen(dir is null, "references/new-cmud/CMUD is not present");
        var state = CmudLayoutImport.Read(Path.Combine(dir!, "Aardwolf", "Aardwolf.xly"), "Aardwolf")!;
        Assert.Equal(ToolIds.Output, Assert.Single(state.Root!.Items!).Id);
        Assert.Equal([ToolIds.Map, "window:clantalk", "window:auction", "window:wangrp"], state.Windows.Select(w => w.Root!.Items![0].Id));
        // settings.xly is the package editor's own layout (Tree/Class/Editor panels), not a session's.
        Assert.Null(CmudLayoutImport.Read(Path.Combine(dir!, "settings.xly"), "Aardwolf"));
    }
}
