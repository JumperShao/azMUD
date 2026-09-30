using AMud.App.Tests.Support;
using AMud.App.ViewModels;
using AMud.App.Views;
using AMud.Core.Model;
using Avalonia;
using Avalonia.Controls;
using Button = AMud.Core.Model.Button;
using MenuItem = AMud.Core.Model.MenuItem;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;

namespace AMud.App.Tests;

/// <summary>
/// The package editor's kind icons (the filter bar down the left, the tree rows, the header, New ▾): a profile with one
/// setting of every kind rendered in the dark and light themes (to <c>editor-shots/kind-icons-*.png</c>); and the toolbar
/// row as the title bar on macOS.
/// </summary>
public class SettingsEditorIconTests
{
    /// <summary>One setting of every kind, in a class folder.</summary>
    internal static Profile EveryKindProfile()
    {
        var profile = new Profile { Name = "every-kind.mud" };
        var all = profile.Root.Add(new ClassFolder { Name = "Every kind" });
        all.Add(new Alias { Name = "eb", Script = "eat bread" });
        all.Add(new Trigger { Pattern = "You get (%d) coins", Script = "#var gold %1" });
        all.Add(new Variable { Name = "food", Value = "bread" });
        all.Add(new Alarm { TimeSpec = "*60", Script = "#echo tick" });
        all.Add(new Macro { Key = "F5", Script = "look" });
        all.Add(new Button { Caption = "Loot", Script = "get all corpse" });
        all.Add(new EventSetting { EventName = "onConnect", Script = "#echo connected" });
        all.Add(new PathSetting { Name = "bank", Speedwalk = "3n2e" });
        all.Add(new Gauge { Caption = "HP", ValueExpression = "@hp", MaxExpression = "@maxhp" });
        all.Add(new StatusBarItem { Name = "gold", Expression = "Gold: @gold" });
        all.Add(new FunctionSetting { Name = "double", Script = "#return %1*2" });
        all.Add(new MenuItem { Caption = "Look", Script = "look" });
        all.Add(new TabWord { Name = "Zugg" });
        all.Add(new DirectionSetting { Character = "n", ReverseCharacter = "s", Commands = { "north" } });
        all.Add(new LocationSetting { Name = "bank", RoomId = 42 });
        all.Add(new ClassFolder { Name = "Nested class" }).Add(new Alias { Name = "nx", Script = "say nested" });
        return profile;
    }

    [AvaloniaFact]
    public void EveryKind_HasAnIconGeometry()
    {
        var app = Application.Current!;
        foreach (var kind in Enum.GetValues<SettingKind>())
        {
            var key = SettingKindIcons.KeyFor(kind);
            Assert.True(app.TryGetResource(key, app.ActualThemeVariant, out var geometry), $"{kind}: no resource {key}");
            Assert.IsAssignableFrom<Avalonia.Media.Geometry>(geometry);
            Assert.Same(geometry, SettingKindIcons.GeometryFor(kind));
        }
        foreach (var key in new[] { SettingKindIcons.AllKey, SettingKindIcons.ClassTreeKey })
        {
            Assert.True(app.TryGetResource(key, app.ActualThemeVariant, out var icon), $"no resource {key}");
            Assert.IsAssignableFrom<Avalonia.Media.Geometry>(icon);
        }
        // Shared with the main toolbar: one geometry for the same thing.
        Assert.Equal("ToolbarIconTriggers", SettingKindIcons.KeyFor(SettingKind.Trigger));
        Assert.Equal("ToolbarIconMacros", SettingKindIcons.KeyFor(SettingKind.Macro));
    }

    [AvaloniaFact]
    public void Editor_OnMacOS_TheToolbarIsTheTitleBar()
    {
        var editor = new SettingsEditorViewModel(EveryKindProfile(), _ => { }, () => { });
        var window = new SettingsEditorWindow { DataContext = editor, Width = 1500, Height = 700 };
        window.Show();
        Ui.Drain();
        var mac = AMud.App.Services.PlatformInfo.IsMacOS;
        Assert.Equal(mac, window.ExtendClientAreaToDecorationsHint);
        Assert.Equal(mac, window.Classes.Contains("mac"));
        var title = window.FindControl<TextBlock>("WindowTitleText")!;
        Assert.Equal(editor.Title, title.Text);
        Assert.Equal(mac, title.IsEffectivelyVisible);
        if (mac)
        {
            Assert.Equal(1, title.Opacity);
            window.Width = 900; // the toolbar leaves no room: hidden rather than "…"
            Ui.Drain();
            Assert.Equal(0, title.Opacity);
        }
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("dark")]
    [InlineData("light")]
    public void Editor_RendersEveryKindIcon_WithoutBindingErrors(string variant)
    {
        var app = Application.Current!;
        var previousTheme = app.RequestedThemeVariant;
        using var errors = new BindingErrors();
        app.RequestedThemeVariant = variant == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            var profile = EveryKindProfile();
            var editor = new SettingsEditorViewModel(profile, _ => { }, () => { });
            var window = new SettingsEditorWindow { DataContext = editor, Width = 1180, Height = 760 };
            window.Show();
            Ui.Drain();
            foreach (var node in editor.Nodes.OfType<ClassNodeViewModel>()) node.IsExpanded = true;
            var every = (ClassNodeViewModel)editor.Nodes[0];
            foreach (var node in every.Children.OfType<ClassNodeViewModel>()) node.IsExpanded = true;
            editor.Selected = every.Children.Single(n => n.Kind == SettingKind.Location);
            Ui.Drain();
            using (var frame = window.CaptureRenderedFrame()!) SettingsEditorRenderTests.Save(frame, $"kind-icons-{variant}.png");

            // A checked filter (triggers only).
            editor.KindFilters.Single(f => f.Kind == SettingKind.Trigger).Toggle();
            editor.Selected = every.Children.Single(n => n.Kind == SettingKind.Trigger);
            Ui.Drain();
            using (var frame = window.CaptureRenderedFrame()!) SettingsEditorRenderTests.Save(frame, $"kind-icons-filtered-{variant}.png");

            // The New ▾ menu: an icon for each kind.
            var newMenu = (MenuFlyout)window.Resources["NewMenu"]!;
            newMenu.ShowAt(window.FindControl<Avalonia.Controls.Button>("NewButton")!);
            Ui.Drain();
            var items = newMenu.Items.OfType<Avalonia.Controls.MenuItem>().ToList();
            Assert.All(items, item => Assert.IsType<KindIcon>(item.Icon));
            if (TopLevel.GetTopLevel(items[0]) is { } popup)
                using (var frame = popup.CaptureRenderedFrame()!) SettingsEditorRenderTests.Save(frame, $"kind-icons-new-menu-{variant}.png");
            newMenu.Hide();

            // Wide enough for the window title in the toolbar (macOS, where the toolbar is the title bar).
            window.Width = 1500;
            Ui.Drain();
            using (var frame = window.CaptureRenderedFrame()!) SettingsEditorRenderTests.Save(frame, $"kind-icons-wide-{variant}.png");
            window.Close();
        }
        finally
        {
            app.RequestedThemeVariant = previousTheme;
        }
        Assert.Empty(errors.Errors);
    }
}
