using System.Collections.ObjectModel;
using System.Globalization;
using AMud.App.Preferences;
using AMud.Core.Model;
using PanelDock = Avalonia.Controls.Dock;
using Avalonia.Layout;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AMud.App.ViewModels;

/// <summary>The edge of the output a button bar is on (cMUD's <c>Toolbar1</c>…<c>Toolbar4</c>: top, bottom, left, right, none).</summary>
public enum ButtonBarEdge
{
    Top,
    Bottom,
    Left,
    Right,
    /// <summary>The bar is hidden.</summary>
    None,
}

/// <summary>
/// One of a session's four button bars (cMUD: "each CMUD window has four button bars that can be positioned on the
/// different edges of the window"): its buttons and gauges in order, grouped into stacks (a stacked button goes under
/// the previous one) and split into the ones after the previous button and the right-aligned ones. Shown as a dock strip
/// (<c>ButtonBarTool</c>) or, with <c>ButtonBarStyle</c> fixed, on the output's edge.
/// </summary>
public sealed partial class ButtonBarViewModel(int number) : ViewModelBase
{
    /// <summary>1 to 4 (cMUD's PanelNum, the button's Toolbar option).</summary>
    public int Number { get; } = number;

    public ObservableCollection<ButtonStackViewModel> Stacks { get; } = [];

    /// <summary>The right-aligned buttons (at the bottom of a vertical bar).</summary>
    public ObservableCollection<ButtonStackViewModel> EndStacks { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVertical), nameof(PanelOrientation), nameof(FixedDock), nameof(EndDock), nameof(IsShownFixed), nameof(IsShownDocked))]
    public partial ButtonBarEdge Edge { get; set; } = number switch { 1 => ButtonBarEdge.Top, 2 => ButtonBarEdge.Bottom, 3 => ButtonBarEdge.Left, _ => ButtonBarEdge.Right };

    /// <summary>Fixed on the output's edge (<c>ButtonBarStyle</c> fixed) rather than a dock strip.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShownFixed), nameof(IsShownDocked))]
    public partial bool IsFixed { get; set; }

    public bool HasButtons => Stacks.Count > 0 || EndStacks.Count > 0;

    public bool IsVertical => Edge is ButtonBarEdge.Left or ButtonBarEdge.Right;

    public Orientation PanelOrientation => IsVertical ? Orientation.Vertical : Orientation.Horizontal;

    /// <summary>Where a fixed bar docks in the output document.</summary>
    public PanelDock FixedDock => Edge switch
    {
        ButtonBarEdge.Bottom => PanelDock.Bottom,
        ButtonBarEdge.Left => PanelDock.Left,
        ButtonBarEdge.Right => PanelDock.Right,
        _ => PanelDock.Top,
    };

    /// <summary>Where the right-aligned buttons go.</summary>
    public PanelDock EndDock => IsVertical ? PanelDock.Bottom : PanelDock.Right;

    /// <summary>Shown fixed on the output's edge.</summary>
    public bool IsShownFixed => IsFixed && HasButtons && Edge != ButtonBarEdge.None;

    /// <summary>Shown as a dock strip.</summary>
    public bool IsShownDocked => !IsFixed && HasButtons && Edge != ButtonBarEdge.None;

    /// <summary>Every button and gauge of the bar, in order.</summary>
    public IEnumerable<object> AllItems => Stacks.Concat(EndStacks).SelectMany(s => s.Items);

    /// <summary>Replaces the bar's buttons and gauges (<see cref="ButtonBarItemViewModel"/>, <see cref="ButtonBarGaugeViewModel"/>).</summary>
    public void SetItems(IEnumerable<object> items)
    {
        var had = HasButtons;
        Stacks.Clear();
        EndStacks.Clear();
        var stackOrientation = IsVertical ? Orientation.Horizontal : Orientation.Vertical;
        List<object>? current = null;
        var currentEnd = false;
        void Close()
        {
            if (current is null) return;
            (currentEnd ? EndStacks : Stacks).Add(new ButtonStackViewModel(current, stackOrientation));
            current = null;
        }
        foreach (var item in items)
        {
            var (stacked, right) = item switch
            {
                ButtonBarItemViewModel b => (b.IsStacked, b.IsRightAligned),
                ButtonBarGaugeViewModel g => (g.IsStacked, g.IsRightAligned),
                _ => (false, false),
            };
            if (current is null || !stacked || right != currentEnd)
            {
                Close();
                current = [];
                currentEnd = right;
            }
            current.Add(item);
        }
        Close();
        if (had != HasButtons) OnPropertyChanged(nameof(HasButtons));
        OnPropertyChanged(nameof(IsShownFixed));
        OnPropertyChanged(nameof(IsShownDocked));
    }

    /// <summary>The edge a <c>ToolbarN</c> preference names.</summary>
    public static ButtonBarEdge ParseEdge(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "bottom" or "1" => ButtonBarEdge.Bottom,
        "left" or "2" => ButtonBarEdge.Left,
        "right" or "3" => ButtonBarEdge.Right,
        "none" or "hidden" or "4" => ButtonBarEdge.None,
        _ => ButtonBarEdge.Top,
    };
}

/// <summary>Buttons stacked on each other (cMUD's Stacked option), or a single button.</summary>
public sealed class ButtonStackViewModel(IReadOnlyList<object> items, Orientation orientation)
{
    public IReadOnlyList<object> Items { get; } = items;

    public Orientation Orientation { get; } = orientation;
}

/// <summary>A gauge drawn on a button bar (a gauge button or gauge setting whose Toolbar names the bar).</summary>
public sealed class ButtonBarGaugeViewModel(GaugeViewModel gauge, bool isStacked, bool isRightAligned)
{
    public GaugeViewModel Gauge { get; } = gauge;

    public bool IsStacked { get; } = isStacked;

    public bool IsRightAligned { get; } = isRightAligned;
}

/// <summary>What the button bars need from the session to draw buttons: the default size and the images.</summary>
public sealed record ButtonLook(double DefaultWidth = 0, double DefaultHeight = 0, Func<string, IImage?>? LoadImage = null)
{
    public static ButtonLook Default { get; } = new();
}

/// <summary>
/// cMUD's button options as the importers keep them (<c>button.*</c> extensions: <c>#BUTTON</c>'s positional arguments,
/// the XML attributes, the package's options tags and Lua's properties), read the way cMUD documents them.
/// </summary>
public static class ButtonAppearance
{
    /// <summary>The bar a button or gauge is on: PanelNum (<c>button.panel</c>) or the XML <c>toolbar</c> attribute; null when it names none.</summary>
    public static int? BarNumber(SettingItem item)
    {
        var text = item.GetExtension("button.panel") ?? item.GetExtension("button.toolbar") ?? item.GetExtension("button.panelnum");
        return int.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= 4 ? n : null;
    }

    /// <summary>
    /// The size of a button that is not auto-sized (cMUD's Auto Size off), else (0, 0). #BUTTON's AutoSize argument is
    /// "blank: auto size"; the XML and Lua give true or false.
    /// </summary>
    public static (double Width, double Height) FixedSize(SettingItem item)
    {
        var auto = item.GetExtension("button.autoSize") is not { } a || a.Trim().Length == 0 || PreferenceValues.ParseBool(a) == true;
        if (auto) return (0, 0);
        return (Size(item.GetExtension("button.width")), Size(item.GetExtension("button.height")));
    }

    private static double Size(string? text) =>
        double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d > 0 ? Math.Min(d, 2000) : 0;

    /// <summary>The words of #BUTTON's Options argument (<c>explore</c>, <c>inset</c>, <c>stack</c>, <c>top</c>, <c>right</c>).</summary>
    public static bool HasOption(SettingItem item, string option) =>
        (item.GetExtension("button.options") ?? "").Split(['|', ',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(o => string.Equals(o, option, StringComparison.OrdinalIgnoreCase));

    /// <summary>A true/false option under any of <paramref name="keys"/> (null when none is set).</summary>
    public static bool? Flag(SettingItem item, params string[] keys)
    {
        foreach (var key in keys)
            if (item.GetExtension(key) is { } v && PreferenceValues.ParseBool(v) is { } b) return b;
        return null;
    }

    /// <summary>Stacked under the previous button.</summary>
    public static bool IsStacked(SettingItem item) => Flag(item, "button.stack", "button.dostack", "button.stacked") ?? HasOption(item, "stack");

    /// <summary>On the right edge of the bar.</summary>
    public static bool IsRightAligned(SettingItem item) => Flag(item, "button.alignRight", "button.right") ?? HasOption(item, "right");

    /// <summary>Borders only while the mouse is over it (cMUD's Toolbar Style, "explore").</summary>
    public static bool IsToolStyle(SettingItem item) => Flag(item, "button.toolStyle", "button.explore") ?? HasOption(item, "explore");

    public static bool IsInset(SettingItem item) => Flag(item, "button.inset", "button.doinset") ?? HasOption(item, "inset");

    /// <summary>The image is on top of the caption (Image on Left off, or the "top" option).</summary>
    public static bool ImageOnTop(SettingItem item) => Flag(item, "button.iconLeft") is { } left ? !left : HasOption(item, "top");

    /// <summary>The button colour is ignored (cMUD's Transparent).</summary>
    public static bool IsTransparent(SettingItem item) => Flag(item, "button.transparent") == true;

    /// <summary>The space between the image and the caption (cMUD's Image Margin; -1, the default, centres them).</summary>
    public static double ImageSpacing(SettingItem item) =>
        int.TryParse(item.GetExtension("button.margin")?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var m) && m >= 0 ? Math.Min(m, 64) : 4;
}
