using AMud.App.ViewModels;
using AMud.Mapper.Model;
using AMud.Mapper.UI;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace AMud.App.Views;

/// <summary>
/// View glue for the mapper panel: double-click walking, the context menus (view and edit mode), label and room editing
/// from the map, the search box keys, the viewport size and the theme palette.
/// </summary>
public partial class MapPanel : UserControl
{
    public MapPanel()
    {
        InitializeComponent();
        MapCanvas.WalkToRequested += (_, e) => ViewModel?.WalkTo(e.Room.Id);
        MapCanvas.RoomEditRequested += (_, e) => _ = ViewModel?.EditRoomAsync(e.Room.Id);
        MapCanvas.LabelEditRequested += OnLabelEditRequested;
        MapCanvas.MapContextRequested += OnMapContextRequested;
        MapCanvas.SizeChanged += (_, e) =>
        {
            if (ViewModel is { } vm && e.NewSize.Width > 0) vm.ViewportSize = e.NewSize;
        };
        SearchBox.KeyDown += OnSearchKeyDown;
        FavoritesButton.Click += (_, _) => OpenFavoritesMenu();
        ActualThemeVariantChanged += (_, _) => ApplyTheme();
        KeyDown += OnPanelKeyDown;
    }

    private MapperViewModel? ViewModel => DataContext as MapperViewModel;

    private MapperViewModel? _subscribed;

    /// <summary>The panel's menu bar (cMUD's AutoMapper window menus).</summary>
    public Menu Menu => MapMenu;

    /// <summary>Edit › Find Room: the search box (the main toolbar is shown for it).</summary>
    private void OnFindRoomRequested(object? sender, EventArgs e)
    {
        if (ViewModel is { } vm) vm.ShowMainToolbar = true;
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    // ------------------------------------------------------------------ keys

    /// <summary>
    /// cMUD's mapper keys (Ctrl on every platform, as in cMUD, so they do not clash with the Cmd shortcuts on macOS):
    /// Ctrl-F find, Ctrl-G merge, Ctrl-M move, Ctrl-O map properties, Ctrl-P room properties, Ctrl-Q centre on the selected
    /// room, Ctrl-W centre on the current room (Ctrl-Z stays Undo on Windows and Linux, so Move Rooms to Zone has no key);
    /// with Zone › Keyboard Creation on, the keypad's direction keys move and create rooms.
    /// </summary>
    private void OnPanelKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { } vm || e.Handled || e.Source is TextBox) return;
        if (e.KeyModifiers == KeyModifiers.Control)
        {
            System.Windows.Input.ICommand? command = e.Key switch
            {
                Key.F => vm.FindRoomCommand,
                Key.G => vm.MergeSelectionCommand,
                Key.M => vm.MoveSelectionCommand,
                Key.O => vm.ShowMapPropertiesCommand,
                Key.P => vm.RoomPropertiesCommand,
                Key.Q => vm.CenterOnSelectedCommand,
                Key.W => vm.CenterOnMeCommand,
                _ => null,
            };
            if (command is null || !vm.HasMap) return;
            if (command.CanExecute(null)) command.Execute(null);
            e.Handled = true;
            return;
        }
        if (vm.KeyboardCreation && e.KeyModifiers == KeyModifiers.None && KeypadDirection(e.Key) is { } dir)
        {
            vm.KeyboardMove(dir);
            e.Handled = true;
        }
    }

    /// <summary>The compass direction of a keypad key (8 north, 3 south-east…), or null.</summary>
    internal static MapDir? KeypadDirection(Key key) => key switch
    {
        Key.NumPad8 => MapDir.North,
        Key.NumPad2 => MapDir.South,
        Key.NumPad6 => MapDir.East,
        Key.NumPad4 => MapDir.West,
        Key.NumPad9 => MapDir.NorthEast,
        Key.NumPad7 => MapDir.NorthWest,
        Key.NumPad3 => MapDir.SouthEast,
        Key.NumPad1 => MapDir.SouthWest,
        _ => null,
    };

    /// <summary>The map control (for tests and the screenshot tour).</summary>
    public MapView MapView => MapCanvas;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ApplyTheme();
    }

    /// <summary>Hands the theme's map palette (the <c>Map*Brush</c> resources) to the view model.</summary>
    private void ApplyTheme()
    {
        if (ViewModel is { } vm && TopLevel.GetTopLevel(this) is not null) vm.Theme = MapTheme.FromResources(this);
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (ViewModel is not { } vm) return;
        switch (e.Key)
        {
            case Key.Enter when vm.SearchResults.Count > 0:
                vm.ShowResultCommand.Execute(vm.SearchResults[0]);
                e.Handled = true;
                break;
            case Key.Escape:
                vm.CloseSearchCommand.Execute(null);
                MapCanvas.Focus();
                e.Handled = true;
                break;
        }
    }

    private void OnLabelEditRequested(object? sender, MapLabelEventArgs e)
    {
        if (ViewModel is not { } vm) return;
        if (e.Label is { } label) _ = vm.EditLabelAsync(label.Id);
        else _ = vm.AddLabelAsync(e.MapPosition);
    }

    // ------------------------------------------------------------------ context menu

    private void OnMapContextRequested(object? sender, MapContextEventArgs e)
    {
        if (ViewModel is not { } vm) return;
        var items = vm.EditMode ? EditItems(vm, e) : ViewItems(vm, e);
        items.Add(new Separator());
        items.Add(Item(vm.UndoText, () => vm.UndoCommand.Execute(null), vm.UndoCommand.CanExecute(null)));
        items.Add(Item(vm.RedoText, () => vm.RedoCommand.Execute(null), vm.RedoCommand.CanExecute(null)));
        items.Add(new Separator());
        items.Add(Item("Centre on My Location", () => vm.CenterOnMeCommand.Execute(null)));
        items.Add(Item("Zoom to Fit", () => vm.ZoomToFitCommand.Execute(null)));
        items.Add(Item("Zone Overview", () => vm.ZoneOverviewCommand.Execute(null)));
        items.Add(Check("Edit Mode", vm.EditMode, () => vm.EditMode = !vm.EditMode));

        var menu = new ContextMenu { ItemsSource = items, Placement = PlacementMode.Pointer };
        menu.Closed += (_, _) => MapCanvas.ContextMenu = null;
        MapCanvas.ContextMenu = menu;
        menu.Open(MapCanvas);
    }

    /// <summary>The view-mode menu: walking and teleporting, room properties, delete.</summary>
    private static List<Control> ViewItems(MapperViewModel vm, MapContextEventArgs e)
    {
        var items = new List<Control>();
        if (e.Room is not { } room) return items;
        vm.View.Select(room.Id);
        var id = room.Id;
        items.Add(Header(RoomTitle(room)));
        items.Add(new Separator());
        items.Add(Item("Walk Here", () => vm.WalkTo(id)));
        items.Add(Item("Set as Current Room", () => vm.Teleport(id)));
        items.Add(Item("Room Properties…", () => _ = vm.EditRoomAsync(id)));
        items.Add(Item("Add to Favourites…", () => _ = vm.AddToFavoritesAsync(id)));
        items.Add(Item("Execute Room Script", () => vm.ExecuteRoomScript(id)));
        items.Add(Item("Delete Room", () => vm.DeleteRoom(id)));
        return items;
    }

    /// <summary>The edit-mode menu for a room, a link, a label or empty space.</summary>
    private static List<Control> EditItems(MapperViewModel vm, MapContextEventArgs e)
    {
        var items = new List<Control>();
        var view = vm.View;
        var map = vm.Map;
        if (map is null) return items;
        var db = map.Database;

        if (e.Room is { } room)
        {
            var id = room.Id;
            var linkFrom = view.SelectedRoomId;
            if (!view.SelectedRoomIds.Contains(id)) view.Select(id);
            var targets = vm.TargetRooms(id);
            var plural = targets.Count > 1 ? $" ({targets.Count} rooms)" : "";
            items.Add(Header(RoomTitle(room) + plural));
            items.Add(new Separator());
            items.Add(Item("Walk Here", () => vm.WalkTo(id)));
            items.Add(Item("Set as Current Room", () => vm.Teleport(id)));
            items.Add(Item("Room Properties…", () => _ = vm.EditRoomAsync(id)));
            items.Add(Submenu("Colour", vm.RoomColors.Select(c => (Control)Swatch(c, () => vm.SetRoomColor(id, c.Color)))));
            items.Add(Submenu("Kind", vm.RoomKinds.Select(k => (Control)Check(k.Name.Length > 0 ? k.Name : $"Kind {k.Id}", room.KindId == k.Id, () => vm.SetRoomKind(id, k.Id)))));
            if (linkFrom >= 0 && linkFrom != id && db.GetRoom(linkFrom) is { } from)
                items.Add(Item($"Link from {RoomTitle(from)}", () => vm.LinkRoomsBetween(linkFrom, id)));
            var exits = db.ExitsFrom(id).ToList();
            if (exits.Count > 0)
                items.Add(Submenu("Unlink", exits.Select(x => (Control)Item(ExitTitle(db, x), () => vm.DeleteLink(x.Id)))));
            var zones = vm.Zones.Where(z => z.Id != room.ZoneId).Select(z => (Control)Item(z.Name, () => vm.MoveRoomsToZone(id, z.Id))).ToList();
            zones.Insert(0, Item("New Zone…", () => _ = vm.MoveRoomsToNewZoneAsync(id)));
            if (zones.Count > 1) zones.Insert(1, new Separator());
            items.Add(Submenu("Move to Zone", zones));
            items.Add(Item(targets.Count > 1 ? $"Move {targets.Count} Rooms…" : "Move…", () => _ = vm.MoveRoomsAsync(id)));
            items.Add(Item(targets.Count > 1 ? $"Merge {targets.Count} Rooms" : "Merge Stacked Rooms", () => vm.MergeRooms(id), vm.CanMergeRooms(id)));
            items.Add(new Separator());
            items.Add(Item("Add to Favourites…", () => _ = vm.AddToFavoritesAsync(id)));
            items.Add(Item("Edit Room Script…", () => vm.EditRoomScript(id)));
            items.Add(Item("Execute Room Script", () => vm.ExecuteRoomScript(id)));
            items.Add(new Separator());
            items.Add(Item(targets.Count > 1 ? $"Delete {targets.Count} Rooms" : "Delete Room", () => vm.DeleteSelectionCommand.Execute(null)));
            return items;
        }

        if (e.Exit is { } exit)
        {
            if (e.BendIndex is { } bend) view.SelectBend(exit.Id, bend);
            else view.SelectExit(exit.Id);
            var reverse = db.Exits.Get(exit.ReverseId) is { } r && r.FromId == exit.ToId ? r : null;
            var fromName = RoomTitle(db.GetRoom(exit.FromId));
            var toName = exit.IsStub ? "(unexplored)" : RoomTitle(db.GetRoom(exit.ToId));
            items.Add(Header($"{fromName} {(reverse is null ? "→" : "↔")} {toName}"));
            items.Add(new Separator());
            if (!exit.IsStub)
            {
                items.Add(Check($"One Way: {fromName} → {toName}", reverse is null, () => vm.SetOneWay(exit.Id)));
                if (reverse is not null) items.Add(Item($"One Way: {toName} → {fromName}", () => vm.SetOneWay(reverse.Id)));
                else items.Add(Item("Two Way", () => vm.SetTwoWay(exit.Id)));
            }
            var kind = exit.Kind is { IsLocked: true } ? DoorKind.Locked : exit.Kind is { IsDoor: true } ? DoorKind.Door : DoorKind.None;
            items.Add(Submenu("Door",
            [
                Check("No Door", kind == DoorKind.None, () => vm.SetDoor(exit.Id, DoorKind.None)),
                Check("Door", kind == DoorKind.Door, () => vm.SetDoor(exit.Id, DoorKind.Door)),
                Check("Locked Door", kind == DoorKind.Locked, () => vm.SetDoor(exit.Id, DoorKind.Locked)),
            ]));
            items.Add(Item(exit.DoorName.Length > 0 ? $"Door Name ({exit.DoorName})…" : "Door Name…", () => _ = vm.EditDoorNameAsync(exit.Id)));
            if (view.LinkVisualOf(exit.Id) is not null)
            {
                // Bends (MetaTbl) of a link drawn as a line: add one where the menu was opened, remove the one under
                // the pointer, or all of them.
                items.Add(new Separator());
                var bendAt = e.MapPosition;
                if (e.BendIndex is { } index) items.Add(Item("Remove Bend", () => vm.RemoveBend(exit.Id, index)));
                else items.Add(Item("Add Bend Here", () => vm.AddBendAt(exit.Id, bendAt)));
                items.Add(Item("Straighten Link", () => vm.StraightenLink(exit.Id), exit.Bends.Count > 0));
            }
            items.Add(new Separator());
            items.Add(Item("Delete Link", () => vm.DeleteLink(exit.Id)));
            return items;
        }

        if (e.Label is { } label)
        {
            view.SelectLabel(label.Id);
            items.Add(Header($"Label “{label.Text}”"));
            items.Add(new Separator());
            items.Add(Item("Edit Text…", () => _ = vm.EditLabelAsync(label.Id)));
            items.Add(Item("Delete Label", () => vm.DeleteLabel(label.Id)));
            return items;
        }

        var at = e.MapPosition;
        items.Add(Item("Add Room Here", () => vm.CreateRoomAt(at)));
        items.Add(Item("Add Label Here…", () => _ = vm.AddLabelAsync(at)));
        items.Add(Item("Zone Properties…", () => _ = vm.EditZoneAsync()));
        items.Add(Item("Zone Script…", () => vm.EditZoneScript()));
        if (view.SelectedRoomIds.Count + view.SelectedExitIds.Count + view.SelectedLabelIds.Count > 0)
            items.Add(Item("Delete Selection", () => vm.DeleteSelectionCommand.Execute(null)));
        return items;
    }

    // ------------------------------------------------------------------ favourites

    /// <summary>The toolbar's ★: the favourites (folders as sub-menus), each with Show, Walk To Room, Rename and Remove.</summary>
    private void OpenFavoritesMenu()
    {
        if (ViewModel is not { } vm) return;
        var items = FavoriteItems(vm);
        var menu = new ContextMenu { ItemsSource = items, Placement = PlacementMode.Bottom };
        menu.Closed += (_, _) => FavoritesButton.ContextMenu = null;
        FavoritesButton.ContextMenu = menu;
        menu.Open(FavoritesButton);
    }

    /// <summary>The favourites menu's entries (tests use them too).</summary>
    internal static List<Control> FavoriteItems(MapperViewModel vm)
    {
        var items = new List<Control>();
        List<Control> Children(int parentId)
        {
            var list = new List<Control>();
            foreach (var item in vm.Favorites.Where(f => f.Favorite.ParentId == parentId || parentId < 0 && f.Depth == 0))
            {
                if (item.IsFolder)
                {
                    var sub = Children(item.Favorite.Id);
                    sub.Add(new Separator());
                    sub.Add(Item("Rename Folder…", () => _ = vm.RenameFavoriteAsync(item)));
                    sub.Add(Item("Remove Folder", () => vm.RemoveFavorite(item)));
                    list.Add(Submenu(item.Name, sub));
                }
                else
                {
                    var entry = Submenu(item.Name,
                    [
                        Item("Show on Map", () => vm.ShowFavorite(item)),
                        Item("Walk To Room", () => vm.WalkToFavorite(item)),
                        new Separator(),
                        Item("Rename…", () => _ = vm.RenameFavoriteAsync(item)),
                        Item("Remove", () => vm.RemoveFavorite(item)),
                    ]);
                    ToolTip.SetTip(entry, item.RoomText);
                    list.Add(entry);
                }
            }
            return list;
        }
        items.AddRange(Children(-1));
        if (items.Count == 0) items.Add(Header("No favourites yet (right-click a room › Add to Favourites)"));
        items.Add(new Separator());
        if (vm.CurrentRoom is { } here) items.Add(Item("Add My Location…", () => _ = vm.AddToFavoritesAsync(here.Id)));
        items.Add(Item("New Folder…", () => _ = vm.AddFavoriteFolderAsync()));
        return items;
    }

    private static string RoomTitle(MapRoom? room) =>
        room is null ? "?" : room.Name.Length > 0 ? room.Name : "Room " + room.Id;

    private static string ExitTitle(MapDatabase db, MapExit exit)
    {
        var dir = exit.Command.Length > 0 ? exit.Command : exit.Direction.LongName();
        return exit.IsStub ? $"{dir} (unexplored)" : $"{dir} → {RoomTitle(db.GetRoom(exit.ToId))}";
    }

    private static MenuItem Header(string text) => new() { Header = text, IsEnabled = false };

    private static MenuItem Item(string header, Action action, bool enabled = true)
    {
        var item = new MenuItem { Header = header, IsEnabled = enabled };
        item.Click += (_, _) => action();
        return item;
    }

    private static MenuItem Check(string header, bool isChecked, Action action)
    {
        var item = Item(header, action);
        item.ToggleType = MenuItemToggleType.CheckBox;
        item.IsChecked = isChecked;
        return item;
    }

    private static MenuItem Submenu(string header, IEnumerable<Control> children) =>
        new() { Header = header, ItemsSource = children.ToList() };

    private static MenuItem Swatch(RoomColorChoice choice, Action action)
    {
        var item = Item(choice.Name, action);
        item.Icon = new Rectangle
        {
            Width = 12, Height = 12, Fill = choice.Brush, Stroke = Brushes.Gray, StrokeThickness = 1,
        };
        return item;
    }

    /// <summary>Menu entries of the last context menu (tests).</summary>
    internal IEnumerable<MenuItem> ContextMenuItems =>
        MapCanvas.ContextMenu?.ItemsSource?.OfType<MenuItem>() ?? [];

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_subscribed is not null) _subscribed.FindRoomRequested -= OnFindRoomRequested;
        _subscribed = ViewModel;
        if (_subscribed is not null) _subscribed.FindRoomRequested += OnFindRoomRequested;
        if (ViewModel is { } vm && MapCanvas.Bounds.Width > 0) vm.ViewportSize = MapCanvas.Bounds.Size;
        ApplyTheme();
    }

    /// <summary>Raises a menu item's click (tests).</summary>
    internal static void Click(MenuItem item) => item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
}
