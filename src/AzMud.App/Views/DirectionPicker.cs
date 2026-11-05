using AzMud.Mapper.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.VisualTree;

namespace AzMud.App.Views;

/// <summary>
/// A text shown in a window's status bar while the pointer is over the control (cMUD's hints at the bottom of Room
/// Properties). A window reads it from the control under the pointer or its nearest ancestor that has one.
/// </summary>
public static class StatusHint
{
    public static readonly AttachedProperty<string?> TextProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("Text", typeof(StatusHint));

    public static string? GetText(Control control) => control.GetValue(TextProperty);

    public static void SetText(Control control, string? value) => control.SetValue(TextProperty, value);

    /// <summary>The hint of <paramref name="source"/> or its nearest ancestor that has one.</summary>
    public static string? Find(object? source)
    {
        for (var visual = source as Visual; visual is not null; visual = visual.GetVisualParent())
            if (visual is Control c && GetText(c) is { Length: > 0 } text) return text;
        return null;
    }
}

/// <summary>
/// cMUD's direction picker (Room Properties: a link's From and To compasses, the label position): the eight compass
/// directions around a rose, with up, down and other in a column on the right when <see cref="ShowLevels"/> is set.
/// A click picks a direction; clicking the picked one again, or the rose, picks none (<see cref="MapDir.None"/>: the link
/// is not drawn, the room has no label).
/// </summary>
public sealed class DirectionPicker : UserControl
{
    public static readonly StyledProperty<MapDir> DirectionProperty =
        AvaloniaProperty.Register<DirectionPicker, MapDir>(nameof(Direction), MapDir.None, defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<bool> ShowLevelsProperty =
        AvaloniaProperty.Register<DirectionPicker, bool>(nameof(ShowLevels), true);

    private readonly Dictionary<MapDir, ToggleButton> _buttons = [];
    private readonly Control _levels;
    private bool _syncing;

    public DirectionPicker()
    {
        var compass = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto"),
        };
        Place(compass, MapDir.NorthWest, "nw", 0, 0);
        Place(compass, MapDir.North, "N", 0, 1);
        Place(compass, MapDir.NorthEast, "ne", 0, 2);
        Place(compass, MapDir.West, "W", 1, 0);
        Place(compass, MapDir.East, "E", 1, 2);
        Place(compass, MapDir.SouthWest, "sw", 2, 0);
        Place(compass, MapDir.South, "S", 2, 1);
        Place(compass, MapDir.SouthEast, "se", 2, 2);

        var rose = new Button { Classes = { "dirRose" }, Content = new PathIcon() };
        ((PathIcon)rose.Content).Bind(PathIcon.DataProperty, rose.GetResourceObservable("RoomPadRose"));
        rose.Click += (_, _) => Direction = MapDir.None;
        Grid.SetRow(rose, 1);
        Grid.SetColumn(rose, 1);
        compass.Children.Add(rose);

        var levels = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto"), Margin = new Thickness(6, 0, 0, 0) };
        Place(levels, MapDir.Up, "up", 0, 0);
        Place(levels, MapDir.Down, "down", 1, 0);
        Place(levels, MapDir.Other, "other", 2, 0);
        _levels = levels;

        Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { compass, levels } };
        Sync();
    }

    /// <summary>The direction picked; <see cref="MapDir.None"/> when none is.</summary>
    public MapDir Direction
    {
        get => GetValue(DirectionProperty);
        set => SetValue(DirectionProperty, value);
    }

    /// <summary>Shows up, down and other (a link's compass); the label position has only the compass.</summary>
    public bool ShowLevels
    {
        get => GetValue(ShowLevelsProperty);
        set => SetValue(ShowLevelsProperty, value);
    }

    /// <summary>The button of <paramref name="direction"/> (tests).</summary>
    public ToggleButton? ButtonOf(MapDir direction) => _buttons.GetValueOrDefault(direction);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DirectionProperty || change.Property == ShowLevelsProperty) Sync();
    }

    private void Place(Grid grid, MapDir direction, string caption, int row, int column)
    {
        var button = new ToggleButton { Content = caption, Classes = { "dir" } };
        if (caption.Length == 1) button.Classes.Add("cardinal");
        if (!direction.IsCompass()) button.Classes.Add("level");
        button.IsCheckedChanged += (_, _) =>
        {
            if (_syncing) return;
            Direction = Direction == direction ? MapDir.None : direction;
            Sync();
        };
        Grid.SetRow(button, row);
        Grid.SetColumn(button, column);
        grid.Children.Add(button);
        _buttons[direction] = button;
    }

    private void Sync()
    {
        _syncing = true;
        try
        {
            foreach (var (direction, button) in _buttons) button.IsChecked = direction == Direction;
            _levels.IsVisible = ShowLevels;
        }
        finally
        {
            _syncing = false;
        }
    }
}
