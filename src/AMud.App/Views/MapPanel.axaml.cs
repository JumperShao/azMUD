using AMud.App.ViewModels;
using AMud.Mapper.UI;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace AMud.App.Views;

/// <summary>View glue for the mapper panel: double-click walking, the room context menu and the viewport size.</summary>
public partial class MapPanel : UserControl
{
    public MapPanel()
    {
        InitializeComponent();
        MapCanvas.WalkToRequested += (_, e) => ViewModel?.WalkTo(e.Room.Id);
        MapCanvas.MapContextRequested += OnMapContextRequested;
        MapCanvas.SizeChanged += (_, e) =>
        {
            if (ViewModel is { } vm && e.NewSize.Width > 0) vm.ViewportSize = e.NewSize;
        };
    }

    private MapperViewModel? ViewModel => DataContext as MapperViewModel;

    /// <summary>The map control (for tests and the screenshot tour).</summary>
    public MapView MapView => MapCanvas;

    private void OnMapContextRequested(object? sender, MapContextEventArgs e)
    {
        if (ViewModel is not { } vm) return;
        var items = new List<Control>();
        if (e.Room is { } room)
        {
            vm.View.Select(room.Id);
            var id = room.Id;
            items.Add(new MenuItem { Header = $"{(room.Name.Length > 0 ? room.Name : "Room " + room.Id)}", IsEnabled = false });
            items.Add(new Separator());
            items.Add(Item("Walk Here", () => vm.WalkTo(id)));
            items.Add(Item("Set as Current Room", () => vm.Teleport(id)));
            items.Add(Item("Room Properties…", () => _ = vm.EditRoomAsync(id)));
            items.Add(Item("Delete Room", () => vm.DeleteRoom(id)));
            items.Add(new Separator());
        }
        items.Add(Item(vm.UndoText, () => vm.UndoCommand.Execute(null), vm.UndoCommand.CanExecute(null)));
        items.Add(Item(vm.RedoText, () => vm.RedoCommand.Execute(null), vm.RedoCommand.CanExecute(null)));
        items.Add(new Separator());
        items.Add(Item("Centre on My Location", () => vm.CenterOnMeCommand.Execute(null)));
        items.Add(Item("Zoom to Fit", () => vm.ZoomToFitCommand.Execute(null)));

        var menu = new ContextMenu { ItemsSource = items, Placement = PlacementMode.Pointer };
        menu.Closed += (_, _) => MapCanvas.ContextMenu = null;
        MapCanvas.ContextMenu = menu;
        menu.Open(MapCanvas);
    }

    private static MenuItem Item(string header, Action action, bool enabled = true)
    {
        var item = new MenuItem { Header = header, IsEnabled = enabled };
        item.Click += (_, _) => action();
        return item;
    }

    /// <summary>Menu entries of the last context menu (tests).</summary>
    internal IEnumerable<MenuItem> ContextMenuItems =>
        MapCanvas.ContextMenu?.ItemsSource?.OfType<MenuItem>() ?? [];

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (ViewModel is { } vm && MapCanvas.Bounds.Width > 0) vm.ViewportSize = MapCanvas.Bounds.Size;
    }

    /// <summary>Raises a menu item's click (tests).</summary>
    internal static void Click(MenuItem item) => item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
}
