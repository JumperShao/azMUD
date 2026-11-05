using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using AzMud.Import.Xml;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using MenuItem = Avalonia.Controls.MenuItem;

namespace AzMud.App.Tests;

/// <summary>
/// The package editor tree's right-click menu, as cMUD's (<see cref="PackageEditorTreeMenu"/>): its items in cMUD's
/// order, enabled for what the row is (an alias, a trigger, a variable, a class, a location, nothing), and what each
/// does: Enabled, Open in new tab, Show only this Class, Cut/Copy/Paste, Delete Setting, Copy to and Move to through
/// their picker (OK and Cancel, Undo of a move), Export Selection to XML and Execute script. Nothing is saved before Save.
/// </summary>
public class PackageEditorTreeMenuTests
{
    private static readonly string[] CmudOrder =
    [
        "Enabled", "-", "Open in new tab", "Show only this Class", "-", "Cut", "Copy", "Paste", "Delete Setting", "-",
        "Copy to…", "Move to…", "Export Selection to XML", "-", "Execute script",
    ];

    private sealed class Rig : IDisposable
    {
        public Rig(SettingsEditorOptions? options = null)
        {
            // The session (its own classes and a top-level alias), a window, a module and a loaded package.
            Profile = new Profile { Name = "Aardwolf" };
            var autolog = Profile.Root.Add(new ClassFolder { Name = "autolog" });
            autolog.Add(new Alias { Name = "eb", Script = "eat bread" });
            autolog.Add(new Trigger { Pattern = "You are hungry", Script = "eb", Enabled = false });
            autolog.Add(new Variable { Name = "food", Value = "bread" });
            var nested = autolog.Add(new ClassFolder { Name = "nested" });
            nested.Add(new Alias { Name = "nx", Script = "say nested" });
            Profile.Root.Add(new ClassFolder { Name = "spare" });
            Profile.Root.Add(new Alias { Name = "top", Script = "look" });
            var chat = Profile.Root.Add(new ClassFolder { Name = "chat", ObjectType = ClassObjectType.Window });
            chat.Add(new Trigger { Pattern = "* tells you *" });
            var map = Profile.Root.Add(new ClassFolder { Name = "Aardwolf Map", ObjectType = ClassObjectType.Module });
            map.Add(new LocationSetting { Name = "bank", RoomId = 42 });
            map.Add(new ClassFolder { Name = "rooms" });
            var package = Profile.Root.Add(new ClassFolder { Name = "AntiAbuse", ObjectType = ClassObjectType.Module, Transient = true });
            package.SetExtension(AzMud.App.Services.PackageLoader.PackageExtension, "/tmp/antiabuse.pkg");
            package.Add(new ClassFolder { Name = "guards" }).Add(new Alias { Name = "ga", Script = "guard" });

            Editor = new SettingsEditorViewModel(Profile, Changes.Add, () => Saves++, options);
            Window = new SettingsEditorWindow { DataContext = Editor, Width = 1100, Height = 720 };
            Window.Show();
            Ui.Drain();
            // After the window, which sets the real clipboard.
            Editor.SetClipboardText = text =>
            {
                Clipboard = text;
                return Task.CompletedTask;
            };
            Editor.GetClipboardText = () => Task.FromResult(Clipboard);
        }

        public Profile Profile { get; }
        public SettingsEditorViewModel Editor { get; }
        public SettingsEditorWindow Window { get; }
        public List<SettingItem?> Changes { get; } = [];
        public int Saves { get; private set; }
        public string? Clipboard { get; set; }

        public ContextMenu Menu => Window.TreeMenu!;

        public SettingNodeViewModel Node(string label) => Editor.AllNodes().Single(n => n.Label == label);

        public SettingNodeViewModel Select(string label)
        {
            var node = Node(label);
            Editor.SelectItem(node.Model);
            Ui.Drain();
            return node;
        }

        public MenuItem Item(string header) => Menu.Items.OfType<MenuItem>().Single(i => (string?)i.Header == header);

        /// <summary>The menu as it opens (its Opening reads the clipboard).</summary>
        public void Open()
        {
            Menu.Open(Window.FindControl<Panel>("TreeHost")!);
            Ui.Drain();
        }

        public void Close()
        {
            Menu.Close();
            Ui.Drain();
        }

        /// <summary>Copy to… or Move to…'s submenu opened: its picker, made for the selected setting.</summary>
        public (SettingDestinationPicker View, DestinationPickerViewModel Model) OpenPicker(string header)
        {
            Open();
            var item = Item(header);
            item.IsSubMenuOpen = true;
            Ui.Drain();
            var host = Assert.IsType<MenuItem>(Assert.Single(item.Items));
            var view = Assert.IsType<SettingDestinationPicker>(host.Header);
            return (view, Assert.IsType<DestinationPickerViewModel>(view.DataContext));
        }

        public void Dispose() => Window.Close();
    }

    private static bool IsOn(MenuItem item) => item.IsEnabled && (item.Command?.CanExecute(item.CommandParameter) ?? true);

    private static void Click(MenuItem item)
    {
        Assert.True(IsOn(item), $"{item.Header} is disabled");
        item.Command!.Execute(item.CommandParameter);
        Ui.Drain();
    }

    private static void Press(Avalonia.Controls.Button button)
    {
        Assert.True(button.Command!.CanExecute(button.CommandParameter), $"{button.Name} is disabled");
        button.Command.Execute(button.CommandParameter);
        Ui.Drain();
    }

    private static List<string> Headers(ContextMenu menu) =>
        menu.Items.OfType<Control>().Where(i => i.IsVisible).Select(i => i is Separator ? "-" : (string)((MenuItem)i).Header!).ToList(); // hidden: Ask Claude… without Claude Code

    // ------------------------------------------------------------------ the menu

    [AvaloniaFact]
    public void The_menu_has_cMUDs_items_in_cMUDs_order_with_icons_and_shortcuts()
    {
        using var rig = new Rig();
        Assert.Equal(CmudOrder, Headers(rig.Menu));

        // Enabled is a check item; the rest have silhouette icons (Copy to and Move to have their submenu's ▸).
        Assert.Equal(MenuItemToggleType.CheckBox, rig.Item("Enabled").ToggleType);
        foreach (var header in new[] { "Open in new tab", "Show only this Class", "Cut", "Copy", "Paste", "Delete Setting", "Export Selection to XML", "Execute script" })
            Assert.NotNull(Assert.IsType<PathIcon>(rig.Item(header).Icon).Data);
        Assert.All(new[] { "Copy to…", "Move to…" }, header => Assert.IsType<SettingDestinationPicker>(((MenuItem)Assert.Single(rig.Item(header).Items)!).Header));

        // The shortcuts as the menu bar shows them: ⌘ on macOS, Ctrl elsewhere.
        var primary = AzMud.App.Services.PlatformInfo.IsMacOS ? KeyModifiers.Meta : KeyModifiers.Control;
        Assert.Equal(new KeyGesture(Key.X, primary), rig.Item("Cut").InputGesture);
        Assert.Equal(new KeyGesture(Key.C, primary), rig.Item("Copy").InputGesture);
        Assert.Equal(new KeyGesture(Key.V, primary), rig.Item("Paste").InputGesture);
        Assert.Null(rig.Item("Delete Setting").InputGesture);
        var bar = NativeMenu.GetMenu(rig.Window)!;
        var edit = bar.Items.OfType<NativeMenuItem>().Single(i => i.Header == "Edit").Menu!;
        Assert.Equal(edit.Items.OfType<NativeMenuItem>().Single(i => i.Header == "Cut").Gesture, rig.Item("Cut").InputGesture);
    }

    [AvaloniaFact]
    public void A_right_click_on_a_row_selects_it_and_opens_the_menu()
    {
        using var rig = new Rig();
        rig.Select("top");
        var node = rig.Node("eb");
        var row = rig.Window.FindControl<ListBox>("Tree")!.GetVisualDescendants().OfType<ListBoxItem>().First(i => ReferenceEquals(i.DataContext, node));
        var at = row.TranslatePoint(new Point(60, 10), rig.Window)!.Value;
        rig.Window.MouseDown(at, MouseButton.Right);
        rig.Window.MouseUp(at, MouseButton.Right);
        Ui.Drain();
        Assert.Same(node, rig.Editor.Selected);
        Assert.True(rig.Menu.IsOpen);
        Assert.True(rig.Item("Enabled").IsChecked);
        rig.Close();
    }

    [AvaloniaTheory]
    [InlineData("dark")]
    [InlineData("light")]
    public void The_menu_and_its_picker_render_without_binding_errors(string variant)
    {
        var app = Application.Current!;
        var previous = app.RequestedThemeVariant;
        using var errors = new BindingErrors();
        app.RequestedThemeVariant = variant == "dark" ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
        try
        {
            using var rig = new Rig();
            rig.Select("eb");
            rig.Open();
            if (TopLevel.GetTopLevel(rig.Item("Enabled")) is { } menu)
                using (var frame = menu.CaptureRenderedFrame()!) SettingsEditorRenderTests.Save(frame, $"tree-menu-{variant}.png");
            var (view, picker) = rig.OpenPicker("Move to…");
            picker.Selected = picker.All().Single(p => p.Label == "rooms");
            Ui.Drain();
            if (TopLevel.GetTopLevel(view) is { } popup)
                using (var frame = popup.CaptureRenderedFrame()!) SettingsEditorRenderTests.Save(frame, $"tree-menu-move-to-{variant}.png");
            rig.Close();

            // A class opened in a tab of its own, with its ✕.
            rig.Select("nx");
            Assert.False(rig.Editor.HasClassTabs); // no strip: the packages are chosen in the toolbar's box and the tree
            Assert.False(rig.Window.FindControl<ListBox>("PackageTabs")!.IsEffectivelyVisible);
            using (var frame = rig.Window.CaptureRenderedFrame()!) SettingsEditorRenderTests.Save(frame, $"editor-no-tab-strip-{variant}.png");
            rig.Editor.OpenInNewTab();
            Ui.Drain();
            Assert.True(rig.Editor.HasClassTabs);
            Assert.True(rig.Window.FindControl<ListBox>("PackageTabs")!.IsEffectivelyVisible);
            using (var frame = rig.Window.CaptureRenderedFrame()!) SettingsEditorRenderTests.Save(frame, $"tree-menu-class-tab-{variant}.png");
        }
        finally
        {
            app.RequestedThemeVariant = previous;
        }
        Assert.True(errors.Errors.Count == 0, string.Join("\n", errors.Errors));
    }

    // ------------------------------------------------------------------ enabled per kind

    /// <summary>Which items are enabled (by header) for the selection.</summary>
    private static List<string> EnabledItems(Rig rig)
    {
        rig.Open();
        var on = rig.Menu.Items.OfType<MenuItem>().Where(IsOn).Select(i => (string)i.Header!).ToList();
        rig.Close();
        return on;
    }

    [AvaloniaFact]
    public void Items_are_enabled_for_what_the_row_is()
    {
        using var rig = new Rig();
        string[] always = ["Enabled", "Open in new tab", "Cut", "Copy", "Delete Setting", "Copy to…", "Move to…", "Export Selection to XML"];

        // An alias in a class: everything but Paste (the clipboard is empty); Enabled checked.
        rig.Select("eb");
        Assert.Equal([.. always.Take(2), "Show only this Class", .. always.Skip(2), "Execute script"], EnabledItems(rig));
        Assert.True(rig.Item("Enabled").IsChecked);

        // A disabled trigger: the same, Enabled unchecked.
        rig.Select("You are hungry");
        Assert.Contains("Execute script", EnabledItems(rig));
        Assert.False(rig.Item("Enabled").IsChecked);

        // A variable and a location have no script.
        foreach (var label in new[] { "food", "bank" })
        {
            rig.Select(label);
            var on = EnabledItems(rig);
            Assert.DoesNotContain("Execute script", on);
            Assert.Contains("Enabled", on);
            Assert.Contains("Show only this Class", on);
            Assert.True(rig.Item("Enabled").IsChecked);
        }

        // A class: the same menu, without Execute script.
        rig.Select("autolog");
        Assert.Equal([.. always.Take(2), "Show only this Class", .. always.Skip(2)], EnabledItems(rig));

        // A setting at the session's top level has no class to show alone.
        rig.Select("top");
        Assert.DoesNotContain("Show only this Class", EnabledItems(rig));

        // Settings on the clipboard: Paste (read as the menu opens).
        rig.Clipboard = PackageEditorTreeMenuTests.Xml(new Alias { Name = "pasted", Script = "say hi" });
        Assert.Contains("Paste", EnabledItems(rig));
        rig.Clipboard = "just some text";
        Assert.DoesNotContain("Paste", EnabledItems(rig));

        // Nothing selected: only Paste can be enabled, and Enabled is not checked.
        rig.Editor.Selected = null;
        Ui.Drain();
        Assert.Empty(EnabledItems(rig));
        Assert.False(rig.Item("Enabled").IsChecked);
        rig.Clipboard = PackageEditorTreeMenuTests.Xml(new Alias { Name = "pasted", Script = "say hi" });
        Assert.Equal(["Paste"], EnabledItems(rig));
    }

    private static string Xml(SettingItem item)
    {
        var profile = new Profile { Name = "clip" };
        profile.Root.Add(item);
        return SettingsEditorViewModel.XmlFor(SettingNodeViewModel.Create(item, new SettingsEditorViewModel(profile, _ => { }, () => { })));
    }

    // ------------------------------------------------------------------ what each item does

    [AvaloniaFact]
    public void Enabled_switches_the_setting_as_an_unsaved_edit()
    {
        using var rig = new Rig();
        var node = rig.Select("eb");
        rig.Open();
        Click(rig.Item("Enabled"));
        Assert.False(node.Enabled);
        Assert.False(rig.Item("Enabled").IsChecked);
        Assert.True(rig.Profile.All<Alias>().Single(a => a.Name == "eb").Enabled); // not before Save
        Assert.True(rig.Editor.IsDirty);
        rig.Close();
        rig.Editor.Save();
        Assert.False(rig.Profile.All<Alias>().Single(a => a.Name == "eb").Enabled);
    }

    [AvaloniaFact]
    public void Open_in_new_tab_shows_the_settings_class_in_a_tab_of_its_own()
    {
        using var rig = new Rig();
        var nx = rig.Select("nx");
        Click(rig.Item("Open in new tab"));
        var tab = rig.Editor.SelectedPackage!;
        Assert.Equal(PackageTabKind.Class, tab.Kind);
        Assert.Equal("nested", tab.Name);
        Assert.True(tab.IsClosable);
        Assert.Same(rig.Node("nested"), Assert.Single(rig.Editor.TreeRoots));
        Assert.Same(nx, rig.Editor.Selected);
        Assert.Equal(["(root)", "nested"], rig.Editor.ClassChoices.Select(c => c.Label));

        // Again: the same tab, not a second one; a class opens itself.
        rig.Select("autolog");
        Click(rig.Item("Open in new tab"));
        Assert.Equal(["nested", "autolog"], rig.Editor.Packages.Where(p => p.Kind == PackageTabKind.Class).Select(p => p.Name));
        rig.Select("nx");
        Click(rig.Item("Open in new tab"));
        Assert.Equal(2, rig.Editor.Packages.Count(p => p.Kind == PackageTabKind.Class));
        Assert.Equal("nested", rig.Editor.SelectedPackage!.Name);

        // A setting directly in a package goes to the package's tab, one at the top level to the session's.
        rig.Select("bank");
        Click(rig.Item("Open in new tab"));
        Assert.Equal((PackageTabKind.Package, "Aardwolf Map"), (rig.Editor.SelectedPackage!.Kind, rig.Editor.SelectedPackage.Name));
        rig.Select("top");
        Click(rig.Item("Open in new tab"));
        Assert.Equal(PackageTabKind.Session, rig.Editor.SelectedPackage!.Kind);

        // ✕ closes a class tab; closing the selected one shows All, and the selection stays.
        var nested = rig.Editor.Packages.Single(p => p.Name == "nested");
        rig.Editor.SelectedPackage = nested;
        rig.Select("nx");
        nested.CloseCommand.Execute(null);
        Ui.Drain();
        Assert.DoesNotContain(rig.Editor.Packages, p => p.Name == "nested");
        Assert.Equal(PackageTabKind.All, rig.Editor.SelectedPackage!.Kind);
        Assert.Same(nx, rig.Editor.Selected);

        // A class deleted in the editor loses its tab.
        rig.Editor.DeleteNode(rig.Node("autolog"));
        Assert.DoesNotContain(rig.Editor.Packages, p => p.Kind == PackageTabKind.Class);
    }

    [AvaloniaFact]
    public void Show_only_this_Class_roots_the_tree_at_the_settings_class()
    {
        using var rig = new Rig();
        var eb = rig.Select("eb");
        Click(rig.Item("Show only this Class"));
        var autolog = rig.Node("autolog");
        Assert.Same(autolog, rig.Editor.CurrentClass);
        Assert.Equal(autolog.Children, rig.Editor.TreeRoots);
        Assert.Same(eb, rig.Editor.Selected);
        Assert.Equal("autolog", rig.Editor.SelectedClassChoice!.Label.Trim());

        // On a class: that class.
        rig.Select("nested");
        Click(rig.Item("Show only this Class"));
        Assert.Same(rig.Node("nested"), rig.Editor.CurrentClass);
    }

    [AvaloniaFact]
    public void Cut_Copy_Paste_and_Delete_work_on_the_selected_setting()
    {
        using var rig = new Rig();
        rig.Select("eb");
        Click(rig.Item("Copy"));
        Assert.Contains("eat bread", rig.Clipboard);
        Assert.True(IsOn(rig.Item("Paste"))); // known without reading the clipboard again

        rig.Select("top");
        rig.Open();
        Click(rig.Item("Paste"));
        rig.Close();
        Assert.Equal(2, rig.Editor.AllNodes().Count(n => n.Label == "eb"));
        Assert.True(rig.Editor.Selected!.IsNew);

        rig.Select("food");
        Click(rig.Item("Cut"));
        Assert.DoesNotContain(rig.Editor.AllNodes(), n => n.Label == "food");
        Assert.Contains("food", rig.Clipboard);

        rig.Select("nx");
        Click(rig.Item("Delete Setting")); // asks first in the app (no Ask here)
        Assert.DoesNotContain(rig.Editor.AllNodes(), n => n.Label == "nx");

        // Nothing reaches the live settings before Save.
        Assert.Single(rig.Profile.All<Alias>(), a => a.Name == "eb");
        Assert.Single(rig.Profile.All<Variable>());
        rig.Editor.Save();
        Assert.Equal(2, rig.Profile.All<Alias>().Count(a => a.Name == "eb"));
        Assert.Empty(rig.Profile.All<Variable>());
        Assert.DoesNotContain(rig.Profile.All<Alias>(), a => a.Name == "nx");
    }

    [AvaloniaFact]
    public void The_picker_lists_the_sessions_and_the_packages_modules_and_classes()
    {
        using var rig = new Rig();
        rig.Select("eb");
        var (view, picker) = rig.OpenPicker("Copy to…");
        Assert.Equal("Copy eb to:", picker.Title);
        Assert.Equal(["Aardwolf", "chat", "Aardwolf Map", "AntiAbuse"], picker.Roots.Select(r => r.Label));
        Assert.Equal([DestinationKind.Session, DestinationKind.Window, DestinationKind.Module, DestinationKind.Package], picker.Roots.Select(r => r.Kind));
        Assert.Equal(["autolog", "spare"], picker.Roots[0].Children.Select(c => c.Label));
        Assert.Equal(["nested"], picker.Roots[0].Children[0].Children.Select(c => c.Label));
        Assert.Equal(["rooms"], picker.Roots[2].Children.Select(c => c.Label));
        Assert.Equal(["guards"], picker.Roots[3].Children.Select(c => c.Label));
        Assert.All(picker.All(), place => Assert.NotNull(SettingKindIcons.Find(place.IconKey)));

        // The tree shows them, with their icons; OK waits for a place.
        var tree = view.FindControl<TreeView>("Destinations")!;
        Assert.Same(picker.Roots, tree.ItemsSource);
        Assert.False(view.FindControl<Avalonia.Controls.Button>("OkButton")!.Command!.CanExecute(null));
        Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "AntiAbuse");
        rig.Close();

        // Moving a class: it and what is inside it are not places to go.
        rig.Select("autolog");
        var (_, move) = rig.OpenPicker("Move to…");
        Assert.DoesNotContain(move.All(), p => p.Label is "autolog" or "nested");
        Assert.Contains(move.All(), p => p.Label == "spare");
        rig.Close();
    }

    [AvaloniaFact]
    public void Copy_to_with_OK_copies_the_setting_there_and_Cancel_changes_nothing()
    {
        using var rig = new Rig();
        var eb = rig.Select("eb");

        // Cancel: nothing changes, the menu closes.
        var (view, picker) = rig.OpenPicker("Copy to…");
        picker.Selected = picker.All().Single(p => p.Label == "rooms");
        Press(view.FindControl<Avalonia.Controls.Button>("CancelButton")!);
        Assert.False(rig.Menu.IsOpen);
        Assert.False(rig.Editor.IsDirty);
        Assert.Single(rig.Editor.AllNodes(), n => n.Label == "eb");

        // OK: a copy at the end of the class picked, selected; the original stays.
        (view, picker) = rig.OpenPicker("Copy to…");
        picker.Selected = picker.All().Single(p => p.Label == "rooms");
        Press(view.FindControl<Avalonia.Controls.Button>("OkButton")!);
        Assert.False(rig.Menu.IsOpen);
        var rooms = (ClassNodeViewModel)rig.Node("rooms");
        var copy = Assert.Single(rooms.Children);
        Assert.Equal("eb", copy.Label);
        Assert.True(copy.IsNew);
        Assert.Same(copy, rig.Editor.Selected);
        Assert.Same(eb.Parent, rig.Node("autolog"));
        Assert.Contains("Copied eb to rooms", rig.Editor.StatusText);

        // Unsaved until Save; then in the module's class.
        Assert.Empty(rig.Profile.Root.Children.OfType<ClassFolder>().Single(c => c.Name == "Aardwolf Map").Children.OfType<ClassFolder>().Single().Children);
        rig.Editor.Save();
        var saved = rig.Profile.Root.Children.OfType<ClassFolder>().Single(c => c.Name == "Aardwolf Map").Children.OfType<ClassFolder>().Single();
        Assert.Equal("eat bread", Assert.IsType<Alias>(Assert.Single(saved.Children)).Script);
        Assert.Equal(2, rig.Profile.All<Alias>().Count(a => a.Name == "eb"));
    }

    [AvaloniaFact]
    public void Move_to_moves_the_setting_and_Undo_puts_it_back()
    {
        using var rig = new Rig();
        var eb = rig.Select("eb");
        var (view, picker) = rig.OpenPicker("Move to…");
        Assert.Equal("Move eb to:", picker.Title);
        picker.Selected = picker.All().Single(p => p.Label == "guards");
        Press(view.FindControl<Avalonia.Controls.Button>("OkButton")!);
        var guards = (ClassNodeViewModel)rig.Node("guards");
        Assert.Same(guards, eb.Parent);
        Assert.Contains(eb, guards.Children);
        Assert.True(eb.IsMoved);
        Assert.Same(eb, rig.Editor.Selected);
        Assert.Equal("autolog", rig.Profile.All<Alias>().Single(a => a.Name == "eb").Parent!.Name); // not before Save

        // Undo: back in its class, nothing unsaved; Redo moves it again.
        rig.Editor.Undo();
        Ui.Drain();
        Assert.Same(rig.Node("autolog"), eb.Parent);
        Assert.Equal(0, ((ClassNodeViewModel)rig.Node("autolog")).Children.IndexOf(eb));
        Assert.False(rig.Editor.IsDirty);
        rig.Editor.Redo();
        Assert.Same(guards, eb.Parent);

        // To the session's top level, then Save.
        rig.Select("eb");
        (view, picker) = rig.OpenPicker("Move to…");
        picker.Selected = picker.Roots[0];
        Press(view.FindControl<Avalonia.Controls.Button>("OkButton")!);
        Assert.Null(eb.Parent);
        rig.Editor.Save();
        Assert.Same(rig.Profile.Root, rig.Profile.All<Alias>().Single(a => a.Name == "eb").Parent);

        // To where it is already: nothing changes.
        (view, picker) = rig.OpenPicker("Move to…");
        picker.Selected = picker.Roots[0];
        Press(view.FindControl<Avalonia.Controls.Button>("OkButton")!);
        Assert.False(rig.Editor.IsDirty);
        Assert.Contains("already", rig.Editor.StatusText);
    }

    [AvaloniaFact]
    public async Task Export_Selection_to_XML_writes_the_setting_through_a_save_dialog()
    {
        using var dir = new TempDir();
        using var rig = new Rig();
        string? suggested = null;
        rig.Editor.PickSaveFile = (_, name, _) =>
        {
            suggested = name;
            return Task.FromResult<string?>(dir.File(name));
        };
        rig.Select("You are hungry");
        var item = rig.Item("Export Selection to XML");
        Assert.True(IsOn(item));
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)item.Command!).ExecuteAsync(null);
        var read = CmudXmlReader.ReadFile(dir.File(suggested!)).Profile;
        Assert.Equal("You are hungry", Assert.Single(read.All<Trigger>()).Pattern);
    }

    [AvaloniaFact]
    public void Execute_script_runs_the_settings_script_in_the_session()
    {
        var ran = new List<(string Code, ScriptLanguage Language)>();
        using var rig = new Rig(new SettingsEditorOptions { RunScript = (code, language) => ran.Add((code, language)) });
        rig.Select("eb");
        Click(rig.Item("Execute script"));
        Assert.Equal(("eat bread", ScriptLanguage.ZScript), Assert.Single(ran));
        Assert.False(rig.Editor.IsDirty);
    }
}
