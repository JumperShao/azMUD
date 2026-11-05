using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Core.Text;
using ContentControl = Avalonia.Controls.ContentControl;
using ScrollViewer = Avalonia.Controls.ScrollViewer;
using TextBlock = Avalonia.Controls.TextBlock;
using Avalonia.Headless.XUnit;
using Avalonia.Logging;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

public class SettingsEditorTests
{
    /// <summary>An editor over a profile holding <paramref name="items"/> at the root; records every change callback.</summary>
    private sealed class Harness
    {
        public Harness(params SettingItem[] items)
        {
            Profile = new Profile { Name = "Edit" };
            foreach (var item in items) Profile.Root.Add(item);
            Editor = new SettingsEditorViewModel(Profile, Changes.Add, () => Saves++);
        }

        public Profile Profile { get; }
        public SettingsEditorViewModel Editor { get; }
        public List<SettingItem?> Changes { get; } = [];
        public int Saves { get; private set; }

        public T Node<T>(int index = 0) where T : SettingNodeViewModel => (T)Editor.Nodes[index];

        /// <summary>
        /// Asserts that there are unsaved edits of <paramref name="item"/> only, saves them, and checks that Save reported
        /// exactly that setting to the session.
        /// </summary>
        public void AssertEdited(SettingItem item)
        {
            Assert.True(Editor.IsDirty);
            Assert.Empty(Changes);
            Editor.Save();
            Assert.False(Editor.IsDirty);
            Assert.NotEmpty(Changes);
            Assert.All(Changes, c => Assert.Same(item, c));
            Changes.Clear();
        }

        public void AssertNotEdited()
        {
            Assert.Empty(Changes);
            Assert.False(Editor.IsDirty);
        }
    }

    public static TheoryData<SettingKind, Type, Type> NewKinds => new()
    {
        { SettingKind.Function, typeof(FunctionSetting), typeof(FunctionNodeViewModel) },
        { SettingKind.Menu, typeof(MenuItem), typeof(MenuItemNodeViewModel) },
        { SettingKind.TabWord, typeof(TabWord), typeof(TabWordNodeViewModel) },
        { SettingKind.Direction, typeof(DirectionSetting), typeof(DirectionNodeViewModel) },
        { SettingKind.Location, typeof(LocationSetting), typeof(LocationNodeViewModel) },
    };

    [Theory]
    [MemberData(nameof(NewKinds))]
    public void Add_CreatesEachNewKind(SettingKind kind, Type modelType, Type nodeType)
    {
        var h = new Harness(new ClassFolder { Name = "Stuff" });
        h.Editor.Selected = h.Editor.Nodes[0];
        h.Editor.AddCommand.Execute(kind);

        var folder = (ClassFolder)h.Profile.Root.Children[0];
        Assert.Empty(folder.Children); // a draft until Save
        var node = h.Editor.Selected;
        Assert.NotNull(node);
        Assert.IsType(nodeType, node);
        Assert.True(node!.IsNew);
        Assert.Same(h.Editor.Nodes[0], node.Parent);
        Assert.NotEqual("", node.Label);
        Assert.NotEqual("", node.Badge);
        Assert.True(h.Editor.IsDirty);

        h.Editor.Save();
        var item = Assert.Single(folder.Children);
        Assert.IsType(modelType, item);
        Assert.Equal(kind, item.Kind);
        Assert.Same(item, node.Model);
        Assert.False(node.IsNew);
        Assert.Null(h.Changes.Last()); // a structural change
        Assert.Equal("1 settings in 1 classes", h.Editor.Summary);
    }

    [Fact]
    public void KindNames_And_Badges_ForNewKinds()
    {
        var h = new Harness(new FunctionSetting(), new MenuItem(), new TabWord(), new DirectionSetting(), new LocationSetting());
        Assert.Equal(["Function", "Menu item", "Tab word", "Direction", "Location marker"], h.Editor.Nodes.Select(n => n.KindName));
        Assert.Equal(["F", "M", "⇥", "D", "L"], h.Editor.Nodes.Select(n => n.Badge));
    }

    [Fact]
    public void Function_Properties_WriteThrough()
    {
        var f = new FunctionSetting { Name = "add" };
        var h = new Harness(f);
        var node = h.Node<FunctionNodeViewModel>();
        Assert.Equal("add", node.Label);

        node.ParametersText = "$a,  $b ,";
        Assert.Empty(f.Parameters); // not yet
        Assert.Equal("$a, $b", node.ParametersText);
        h.AssertEdited(f);
        Assert.Equal(["$a", "$b"], f.Parameters);

        node.ParametersText = "$a, $b";
        h.AssertNotEdited();

        node.Script = "#RETURN %1+%2";
        node.Language = ScriptLanguage.Lua;
        h.AssertEdited(f);
        Assert.Equal("#RETURN %1+%2", f.Script);
        Assert.Equal(ScriptLanguage.Lua, f.Language);

        node.Name = "";
        Assert.Equal("(unnamed function)", node.Label);
    }

    [Fact]
    public void MenuItem_Properties_WriteThrough()
    {
        var m = new MenuItem { Caption = "Kick" };
        var h = new Harness(m);
        var node = h.Node<MenuItemNodeViewModel>();
        Assert.Equal("Kick", node.Label);

        var labels = 0;
        node.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(node.Label)) labels++; };
        node.Caption = "-";
        Assert.Equal("──── (separator)", node.Label);
        Assert.Equal(1, labels);
        h.AssertEdited(m);
        Assert.Equal("-", m.Caption);

        node.SubMenuClass = "  Spells ";
        Assert.Equal("Spells", node.SubMenuClass);
        node.SubMenuClass = "";
        node.Name = "kickid";
        node.Script = "kick %selword";
        h.AssertEdited(m);
        Assert.Null(m.SubMenuClass);
        Assert.Equal("kickid", m.Name);
        Assert.Equal("kick %selword", m.Script);

        node.Caption = "";
        Assert.Equal("kickid", node.Label);
    }

    [Fact]
    public void TabWord_Properties_WriteThrough()
    {
        var t = new TabWord { Name = "fireball" };
        var h = new Harness(t);
        var node = h.Node<TabWordNodeViewModel>();
        Assert.Equal("fireball", node.Label);

        node.Value = "cast 'fireball'";
        Assert.Equal("cast 'fireball'", node.Detail);
        h.AssertEdited(t);
        Assert.Equal("cast 'fireball'", t.Value);

        node.Value = "";
        h.AssertEdited(t);
        Assert.Null(t.Value);

        node.Name = "";
        Assert.Equal("(no word)", node.Label);
    }

    [Fact]
    public void Direction_Properties_WriteThrough()
    {
        var d = new DirectionSetting { Character = "h", MapDirection = Direction.NorthWest };
        var h = new Harness(d);
        var node = h.Node<DirectionNodeViewModel>();
        Assert.Equal("h", node.Label);
        Assert.Equal(Direction.NorthWest, node.MapDirection.Value);

        var names = 0;
        node.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(node.Name)) names++; };
        node.Character = "y";
        Assert.Equal(1, names);
        node.ReverseCharacter = "n";
        Assert.Equal("y ⇄ n", node.Label);
        h.AssertEdited(d);
        Assert.Equal("y", d.Name);
        Assert.Equal("n", d.ReverseCharacter);

        node.CommandsText = "northwest | nw";
        Assert.Equal("northwest|nw", node.CommandsText);
        Assert.Equal("northwest | nw · NorthWest", node.Detail);
        h.AssertEdited(d);
        Assert.Equal(["northwest", "nw"], d.Commands);
        Assert.Equal("northwest", d.Command);

        node.MapDirection = DirectionChoice.None;
        Assert.Same(DirectionChoice.None, node.MapDirection);
        h.AssertEdited(d);
        Assert.Null(d.MapDirection);

        node.MapDirection = EnumLists.MapDirections.Single(c => c.Value == Direction.Up);
        h.AssertEdited(d);
        Assert.Equal(Direction.Up, d.MapDirection);

        Assert.Equal("none", EnumLists.MapDirections[0].ToString());
        Assert.Equal(Enum.GetValues<Direction>().Length + 1, EnumLists.MapDirections.Count);
    }

    [Fact]
    public void Location_Properties_WriteThrough()
    {
        var l = new LocationSetting { Name = "Party" };
        var h = new Harness(l);
        var node = h.Node<LocationNodeViewModel>();
        Assert.Equal("Party", node.Label);
        Assert.Null(node.RoomId);
        Assert.Equal("#0000FF", node.ColorText);

        node.RoomId = 42;
        Assert.Equal("room 42", node.Detail);
        h.AssertEdited(l);
        Assert.Equal(42, l.RoomId);

        node.RoomId = null;
        h.AssertEdited(l);
        Assert.Null(l.RoomId);

        node.ColorText = "#ff8000";
        Assert.Equal("#FF8000", node.ColorText);
        h.AssertEdited(l);
        Assert.Equal(new RgbColor(255, 128, 0), l.Color);

        node.ColorText = "orange";
        node.ColorText = "#12345";
        Assert.Equal(new RgbColor(255, 128, 0), l.Color);
        h.AssertNotEdited();

        node.MapGuid = " {ABC} ";
        Assert.Equal("{ABC}", node.MapGuid);
        h.AssertEdited(l);
        Assert.Equal("{ABC}", l.MapGuid);
        node.MapGuid = "";
        h.AssertEdited(l);
        Assert.Null(l.MapGuid);
    }

    [Fact]
    public void Alias_NewFields_WriteThrough()
    {
        var a = new Alias { Name = "kk" };
        var h = new Harness(a);
        var node = h.Node<AliasNodeViewModel>();
        Assert.True(node.ParseArguments);

        node.ParametersText = "$target, $n";
        h.AssertEdited(a);
        Assert.Equal(["$target", "$n"], a.Parameters);

        node.AutoAppend = true;
        node.ParseArguments = false;
        h.AssertEdited(a);
        Assert.True(a.AutoAppend);
        Assert.False(a.ParseArguments);
    }

    [Fact]
    public void Trigger_NewFields_WriteThrough()
    {
        var t = new Trigger { Pattern = "hello" };
        var h = new Harness(t);
        var node = h.Node<TriggerNodeViewModel>();
        Assert.True(node.TriggerOnTrigger);
        Assert.False(node.Verbatim);

        node.Verbatim = true;
        h.AssertEdited(t);
        Assert.True(t.Has(TriggerFlags.Verbatim));

        node.TriggerOnTrigger = false;
        Assert.False(node.TriggerOnTrigger);
        node.TriggerOnTrigger = true;
        h.AssertNotEdited(); // changed back: nothing to save
        Assert.False(t.Has(TriggerFlags.NoTriggerOnTrigger));

        node.LineColor = " red ";
        Assert.Equal("red", node.LineColor);
        node.LineColor = "";
        node.Param = 3;
        h.AssertEdited(t);
        Assert.Null(t.LineColor);
        Assert.Equal(3, t.Param);

        node.TriggerType = TriggerConditionType.Expression;
        h.AssertEdited(t);
        Assert.Equal(TriggerConditionType.Expression, t.TriggerType);
        Assert.False(t.Has(TriggerFlags.OnInput));

        var onInput = 0;
        node.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(node.OnInput)) onInput++; };
        node.TriggerType = TriggerConditionType.CommandInput;
        Assert.Equal(1, onInput);
        h.AssertEdited(t);
        Assert.True(t.Has(TriggerFlags.OnInput));
        Assert.True(t.IsInputTrigger);
    }

    [Fact]
    public void TriggerCondition_LineColor_WriteThrough()
    {
        var t = new Trigger { Pattern = "a" };
        var h = new Harness(t);
        var node = h.Node<TriggerNodeViewModel>();
        node.AddConditionCommand.Execute(null);
        Assert.Empty(t.Conditions);
        h.AssertEdited(t);
        Assert.Single(t.Conditions);

        var state = node.SelectedCondition!;
        state.LineColor = "#00ff00";
        Assert.Null(t.Conditions[0].LineColor);
        h.AssertEdited(t);
        Assert.Equal("#00ff00", t.Conditions[0].LineColor);
    }

    [Fact]
    public void Macro_Options_WriteThrough()
    {
        var m = new Macro { Key = "F5" };
        var h = new Harness(m);
        var node = h.Node<MacroNodeViewModel>();
        Assert.True(node.Send);
        Assert.False(node.Append);
        Assert.False(node.DaisyChain);

        node.Send = false;
        h.AssertEdited(m);
        Assert.Equal(MacroOptions.None, m.Options);

        node.Append = true;
        node.DaisyChain = true;
        h.AssertEdited(m);
        Assert.Equal(MacroOptions.Append | MacroOptions.DaisyChain, m.Options);
    }

    [Fact]
    public void Class_NewFields_WriteThrough()
    {
        var c = new ClassFolder { Name = "Pkg" };
        var h = new Harness(c);
        var node = h.Node<ClassNodeViewModel>();
        Assert.Equal("Class folder", node.KindName);

        var changed = new List<string?>();
        node.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        node.ObjectType = ClassObjectType.Module;
        Assert.True(node.IsModule);
        Assert.Equal("Module", node.KindName);
        Assert.Contains(nameof(node.IsModule), changed);
        Assert.Contains(nameof(node.KindName), changed);
        h.AssertEdited(c);
        Assert.Equal(ClassObjectType.Module, c.ObjectType);

        node.IsModule = false;
        node.ObjectType = ClassObjectType.Map;
        node.IsModule = false; // not a module: unchanged
        Assert.Equal("Map object", node.KindName);
        h.AssertEdited(c);
        Assert.Equal(ClassObjectType.Map, c.ObjectType);

        node.Remove = true;
        node.Hidden = true;
        node.SubMenu = true;
        node.SetDefault = true;
        node.EnableOnConnect = true;
        h.AssertEdited(c);
        Assert.Equal(ClassFlags.Remove | ClassFlags.Hidden | ClassFlags.SubMenu | ClassFlags.SetDefault | ClassFlags.EnableOnConnect, c.Flags);
        node.Hidden = false;
        h.AssertEdited(c);
        Assert.False(c.Has(ClassFlags.Hidden));

        node.OnEnableScript = "#echo on";
        node.OnDisableScript = "#echo off";
        node.ScriptLanguage = ScriptLanguage.Lua;
        h.AssertEdited(c);
        Assert.Equal("#echo on", c.OnEnableScript);
        Assert.Equal("#echo off", c.OnDisableScript);
        Assert.Equal(ScriptLanguage.Lua, c.ScriptLanguage);
    }

    [Fact]
    public void Variable_NewFields_WriteThrough()
    {
        Assert.Contains(VariableType.ExpandedString, EnumLists.VariableTypes);
        Assert.Contains(VariableType.Array, EnumLists.VariableTypes);
        Assert.Contains(VariableType.ComObject, EnumLists.VariableTypes);

        var v = new Variable { Name = "hi" };
        var h = new Harness(v);
        var node = h.Node<VariableNodeViewModel>();
        node.Sorted = true;
        h.AssertEdited(v);
        Assert.True(v.Sorted);

        node.Type = VariableType.ExpandedString;
        node.ParametersText = "$who";
        h.AssertEdited(v);
        Assert.Equal(VariableType.ExpandedString, v.Type);
        Assert.Equal(["$who"], v.Parameters);
    }

    [Fact]
    public void Event_EventNameAndId()
    {
        var e = new EventSetting { EventName = "onConnect" };
        var h = new Harness(e);
        var node = h.Node<EventNodeViewModel>();
        Assert.Equal("onConnect", node.Label);

        node.Name = "greet";
        Assert.Equal("onConnect (greet)", node.Label);
        h.AssertEdited(e);
        Assert.Equal("onConnect", e.EventName);

        var labels = 0;
        node.PropertyChanged += (_, a) => { if (a.PropertyName == nameof(node.Label)) labels++; };
        node.EventName = "onRoomEnter";
        Assert.Equal("onRoomEnter (greet)", node.Label);
        Assert.Equal(1, labels);
        h.AssertEdited(e);
        Assert.Equal("onRoomEnter", e.EventName);
        Assert.Equal("greet", e.Name);

        node.ParametersText = "$room";
        h.AssertEdited(e);
        Assert.Equal(["$room"], e.Parameters);

        node.EventName = "";
        node.Name = "";
        Assert.Equal("(no event)", node.Label);
    }

    [Fact]
    public void Button_TypeVariableToolTip()
    {
        var b = new Button { Caption = "AFK" };
        var h = new Harness(b);
        var node = h.Node<ButtonNodeViewModel>();
        Assert.Contains(ButtonType.MultiState, EnumLists.ButtonTypes);

        var changed = new List<string?>();
        node.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        node.Type = ButtonType.Toggle;
        Assert.True(node.IsToggle);
        Assert.Contains(nameof(node.IsToggle), changed);
        h.AssertEdited(b);
        Assert.True(b.IsToggle);

        node.IsToggle = false;
        Assert.Contains(nameof(node.Type), changed);
        Assert.Equal(ButtonType.Push, node.Type);
        node.Type = ButtonType.Menu;
        Assert.False(node.IsToggle);
        h.AssertEdited(b);
        Assert.Equal(ButtonType.Menu, b.Type);

        node.Variable = "afk";
        node.ToolTip = "Go away";
        h.AssertEdited(b);
        Assert.Equal("afk", b.Variable);
        Assert.Equal("Go away", b.ToolTip);
        node.Variable = "";
        h.AssertEdited(b);
        Assert.Null(b.Variable);

        Assert.Equal("Go away", new ButtonBarItemViewModel(b, (_, _) => { }).ToolTip);
    }

    [Fact]
    public void Gauge_LowExpression_WriteThrough()
    {
        var g = new Gauge { Caption = "HP" };
        var h = new Harness(g);
        var node = h.Node<GaugeNodeViewModel>();
        node.LowExpression = "@maxhp/4";
        h.AssertEdited(g);
        Assert.Equal("@maxhp/4", g.LowExpression);
        node.LowExpression = "";
        h.AssertEdited(g);
        Assert.Null(g.LowExpression);
    }

    [Fact]
    public void Transient_WriteThrough_ForAnyKind()
    {
        var t = new TabWord { Name = "x" };
        var h = new Harness(t);
        var node = h.Node<TabWordNodeViewModel>();
        Assert.False(node.Transient);
        node.Transient = true;
        Assert.False(t.Transient);
        h.AssertEdited(t);
        Assert.True(t.Transient);
        Assert.True(t.IsEffectivelyTransient);
    }

    /// <summary>Every panel (old and new kinds) is found by its DataTemplate and binds without errors.</summary>
    [AvaloniaFact]
    public void EditorWindow_RendersAPanelForEveryKind_WithoutBindingErrors()
    {
        var sink = new CapturingLogSink();
        var previous = Logger.Sink;
        Logger.Sink = sink;
        try
        {
            var trigger = new Trigger { Pattern = "hi", TriggerType = TriggerConditionType.Pattern, LineColor = "red" };
            trigger.Conditions.Add(new TriggerCondition { Pattern = "there", LineColor = "#00ff00" });
            var h = new Harness(
                new ClassFolder { Name = "Module", ObjectType = ClassObjectType.Module, OnEnableScript = "#echo on" },
                new Alias { Name = "kk", Parameters = { "$target" } },
                trigger,
                new Variable { Name = "v", Type = VariableType.ExpandedString, Parameters = { "$a" } },
                new Alarm { TimeSpec = "*5" },
                new Macro { Key = "F1", Options = MacroOptions.Append },
                new Button { Caption = "B", Type = ButtonType.Toggle, ToolTip = "tip" },
                new EventSetting { EventName = "onConnect", Name = "id" },
                new PathSetting { Name = "p", Speedwalk = "3n" },
                new Gauge { Caption = "HP", LowExpression = "10" },
                new StatusBarItem { Name = "s", Expression = "@hp" },
                new FunctionSetting { Name = "add", Parameters = { "$a", "$b" }, Script = "#RETURN 1" },
                new MenuItem { Caption = "Kick", SubMenuClass = "Sub" },
                new TabWord { Name = "fireball", Value = "cast fireball" },
                new DirectionSetting { Character = "n", ReverseCharacter = "s", MapDirection = Direction.North, Commands = { "north", "n" } },
                new LocationSetting { Name = "Party", RoomId = 7 });

            var window = new SettingsEditorWindow { DataContext = h.Editor, Width = 1120, Height = 740 };
            window.Show();
            Ui.Drain();

            var kinds = new HashSet<SettingKind>();
            h.Editor.SelectedPackage = h.Editor.Packages[0]; // All
            foreach (var node in h.Editor.Nodes)
            {
                h.Editor.Selected = node;
                if (node is TriggerNodeViewModel t) t.SelectedCondition = t.Conditions[0];
                foreach (var tab in h.Editor.AvailableTabs)
                {
                    h.Editor.ActiveTab = tab;
                    Ui.Drain();
                    // The header shows "Kind: label", and the kind's Name/Language row template was applied.
                    Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), tb => tb.Text == node.HeaderTitle && tb.IsEffectivelyVisible);
                    var primary = window.GetVisualDescendants().OfType<ContentControl>()
                        .Single(c => ReferenceEquals(c.Content, node) && c.Parent is Avalonia.Controls.Border { Classes: var cls } && cls.Contains("primaryRow"));
                    Assert.NotEmpty(primary.GetVisualDescendants().OfType<TextBlock>());
                }
                kinds.Add(node.Kind);
            }
            Assert.Equal(Enum.GetValues<SettingKind>().Length, kinds.Count);
            window.Close();
        }
        finally
        {
            Logger.Sink = previous;
        }
        Assert.Empty(sink.Errors);
    }

    private sealed class CapturingLogSink : ILogSink
    {
        public List<string> Errors { get; } = [];

        public bool IsEnabled(LogEventLevel level, string area) =>
            level >= LogEventLevel.Warning && area is LogArea.Binding or LogArea.Property;

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate) =>
            Log(level, area, source, messageTemplate, []);

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
        {
            if (IsEnabled(level, area))
                lock (Errors) Errors.Add($"[{area}] {messageTemplate} ({string.Join(", ", propertyValues)}) on {source}");
        }
    }
}
