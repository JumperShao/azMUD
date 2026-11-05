using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using MenuSetting = AzMud.Core.Model.MenuItem;

namespace AzMud.App.Tests;

/// <summary>
/// The menu bar's Scripts menu: the session's #MENU items and menu classes (cMUD puts menu objects on its main menu by
/// customising it), shown while the active session has some, running their commands, and following changes to the
/// settings and to the active tab.
/// </summary>
public class ScriptMenuBarTests
{
    private static MainWindow Show(MainWindowViewModel vm)
    {
        var window = new MainWindow { DataContext = vm, Width = 1000, Height = 700 };
        window.Show();
        Ui.Drain();
        return window;
    }

    private static List<string> Headers(NativeMenu menu) =>
        menu.Items.Select(i => i is NativeMenuItemSeparator ? "-" : ((NativeMenuItem)i).Header ?? "").ToList();

    private static NativeMenu? Scripts(Window window) =>
        NativeMenu.GetMenu(window)!.Items.OfType<NativeMenuItem>().SingleOrDefault(i => i.Header == ScriptMenuBar.Header)?.Menu;

    [AvaloniaFact]
    public async Task Menu_items_and_menu_classes_appear_on_the_menu_bar_run_and_follow_changes()
    {
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Scripts");
        var window = Show(h.ViewModel);
        Assert.Null(Scripts(window)); // no menu items: no Scripts menu

        s.Input.Submit("#VAR target Zugg;#MENU {Look at @target} {look @target}");
        await Ui.WaitUntil(() => Scripts(window) is not null, what: "the Scripts menu");
        var bar = NativeMenu.GetMenu(window)!;
        var headers = bar.Items.OfType<NativeMenuItem>().Select(i => i.Header).ToList();
        Assert.Equal(headers.IndexOf("Window") - 1, headers.IndexOf(ScriptMenuBar.Header)); // just before Window
        var scripts = Scripts(window)!;
        Assert.Equal(["Look at Zugg"], Headers(scripts)); // the caption expanded

        var look = (NativeMenuItem)scripts.Items[0];
        look.Command!.Execute(null);
        await h.WaitSent(s, "look Zugg\r\n");
        Assert.Equal("Look at Zugg", s.MenuCaption); // %caption while it runs

        // A menu class (cMUD's #CLASS name {menu}) becomes a sub-menu with the class's name; one an item already shows
        // as its sub-menu is not repeated.
        var root = s.Session!.Profile.Root;
        var spells = root.Add(new ClassFolder { Name = "Spells", Flags = ClassFlags.SubMenu });
        spells.Add(new MenuSetting { Name = "heal", Caption = "Heal", Script = "cast heal" });
        var food = root.Add(new ClassFolder { Name = "Food", Flags = ClassFlags.SubMenu });
        food.Add(new MenuSetting { Name = "bread", Caption = "Eat bread", Script = "eat bread" });
        root.Add(new MenuSetting { Name = "eat", Caption = "Eat", SubMenuClass = "Food" });
        s.Session.NotifySettingsChanged(null);
        await Ui.WaitUntil(() => Scripts(window)!.Items.Count == 4, what: "the menu class");
        scripts = Scripts(window)!;
        Assert.Equal(["Look at Zugg", "Eat", "-", "Spells"], Headers(scripts));
        var spellMenu = ((NativeMenuItem)scripts.Items[3]).Menu!;
        Assert.Equal(["Heal"], Headers(spellMenu));
        ((NativeMenuItem)spellMenu.Items[0]).Command!.Execute(null);
        await h.WaitSent(s, "cast heal\r\n");
        Assert.Equal(["Eat bread"], Headers(((NativeMenuItem)scripts.Items[1]).Menu!));

        // Disabling a class takes its items away; deleting the rest takes the menu off the bar.
        s.Input.Submit("#T- Spells");
        await Ui.WaitUntil(() => !Headers(Scripts(window)!).Contains("Spells"), what: "the disabled class to go");
        foreach (var item in s.Session.Profile.All<MenuSetting>().ToList()) item.Parent!.Remove(item);
        s.Session.NotifySettingsChanged(null);
        await Ui.WaitUntil(() => Scripts(window) is null, what: "the Scripts menu to go");
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_Scripts_menu_is_the_active_sessions()
    {
        await using var h = TransportHarness.Create();
        var first = await h.ConnectAsync("First");
        first.Input.Submit("#MENU {Wave} {wave}");
        var second = await h.ConnectAsync("Second");
        second.Input.Submit("#MENU {Bow} {bow};#MENU {Smile} {smile}");
        var window = Show(h.ViewModel);

        h.ViewModel.SelectSessionCommand.Execute(first);
        await Ui.WaitUntil(() => Scripts(window) is { } m && Headers(m).SequenceEqual(["Wave"]), what: "the first session's menu");
        h.ViewModel.SelectSessionCommand.Execute(second);
        await Ui.WaitUntil(() => Scripts(window) is { } m && Headers(m).SequenceEqual(["Bow", "Smile"]), what: "the second session's menu");
        ((NativeMenuItem)Scripts(window)!.Items[1]).Command!.Execute(null);
        await h.WaitSent(second, "smile\r\n");
        Assert.DoesNotContain("smile", h.Sent(first));
        window.Close();
    }
}
