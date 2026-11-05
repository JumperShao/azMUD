using AzMud.App.ViewModels;
using Avalonia;
using Avalonia.Controls;

namespace AzMud.App.Controls;

/// <summary>
/// The panel of a button bar's buttons with Auto Position off (and of the buttons floating over the output): each at its
/// button's Left and Top (<see cref="ButtonBarItemViewModel"/>, the item's DataContext), at its own size. It asks for
/// the room its buttons reach, so a bar grows to hold them.
/// </summary>
public sealed class ButtonCanvas : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        double width = 0, height = 0;
        foreach (var child in Children)
        {
            child.Measure(Size.Infinity);
            var (left, top) = PositionOf(child);
            width = Math.Max(width, left + child.DesiredSize.Width);
            height = Math.Max(height, top + child.DesiredSize.Height);
        }
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var child in Children)
        {
            var (left, top) = PositionOf(child);
            child.Arrange(new Rect(new Point(left, top), child.DesiredSize));
        }
        return finalSize;
    }

    private static (double Left, double Top) PositionOf(Control child) =>
        child.DataContext is ButtonBarItemViewModel b ? (b.Left, b.Top) : (0, 0);
}
