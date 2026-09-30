using System.Globalization;

namespace AMud.App.Docking;

/// <summary>The unit of a #MAKEWINDOW coordinate.</summary>
public enum WindowUnit
{
    /// <summary>A number of pixels (<c>height=200</c>).</summary>
    Pixels,
    /// <summary>A percentage of the screen (<c>height=50%</c>).</summary>
    Percent,
    /// <summary>A number of characters of the output font (<c>height=10c</c>).</summary>
    Characters,
}

/// <summary>A #MAKEWINDOW coordinate: pixels, a percentage of the screen or characters.</summary>
public readonly record struct WindowCoordinate(double Value, WindowUnit Unit)
{
    /// <summary>Parses <c>200</c>, <c>50%</c> or <c>10c</c>; null for anything else.</summary>
    public static WindowCoordinate? Parse(string? text)
    {
        var t = text?.Trim() ?? "";
        if (t.Length == 0) return null;
        var unit = WindowUnit.Pixels;
        if (t.EndsWith('%'))
        {
            unit = WindowUnit.Percent;
            t = t[..^1];
        }
        else if (t.EndsWith('c') || t.EndsWith('C'))
        {
            unit = WindowUnit.Characters;
            t = t[..^1];
        }
        return double.TryParse(t.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) && v >= 0
            ? new WindowCoordinate(v, unit)
            : null;
    }

    /// <summary>The coordinate in pixels, for a screen extent (width or height) and a character extent.</summary>
    public double Resolve(double screenExtent, double characterExtent) => Unit switch
    {
        WindowUnit.Percent => Value / 100.0 * screenExtent,
        WindowUnit.Characters => Value * characterExtent,
        _ => Value,
    };
}

/// <summary>Where #MAKEWINDOW docks an internal window.</summary>
public enum WindowAlign
{
    Right,
    Top,
    Bottom,
}

/// <summary>
/// cMUD's #MAKEWINDOW options (the help's <c>option1=value1|option2=value2...</c>): <c>scrolling=yes|no</c>,
/// <c>internal</c> (docked in the session's window at the edge <c>align=left|right|top|bottom</c> names; "Left is
/// currently ignored and functions the same as Right"; the position and size options are then ignored), <c>floating</c>
/// ("stay on top"), <c>top</c>, <c>left</c>, <c>width</c>, <c>height</c> (pixels, <c>xx%</c> of the screen or
/// <c>xxC</c> characters), <c>title</c>, <c>persistant</c> (the position and size are saved when the window closes and
/// restored when it opens) and <c>force</c> (a persistant window ignores the saved values).
/// </summary>
public sealed record MakeWindowOptions
{
    public bool? Scrolling { get; init; }
    public bool Internal { get; init; }
    public WindowAlign Align { get; init; } = WindowAlign.Bottom;
    public bool Floating { get; init; }
    public WindowCoordinate? Left { get; init; }
    public WindowCoordinate? Top { get; init; }
    public WindowCoordinate? Width { get; init; }
    public WindowCoordinate? Height { get; init; }
    public string? Title { get; init; }
    public bool Persistent { get; init; }
    public bool Force { get; init; }

    /// <summary>The window gets its own floating window: it has a position or size and is not internal, or is floating.</summary>
    public bool FloatsWindow => !Internal && (Floating || Left is not null || Top is not null || Width is not null || Height is not null);

    /// <summary>Nothing about where the window goes (it opens at its home or where the layout has it).</summary>
    public bool IsEmpty => !Internal && !FloatsWindow;

    /// <summary>
    /// Reads the options as <c>SessionUi.OpenWindow</c> gets them from the engine (keys lower case, flags with an empty
    /// value). cMUD's spelling <c>persistant</c> and the correct <c>persistent</c> are both accepted.
    /// </summary>
    public static MakeWindowOptions Parse(IReadOnlyDictionary<string, string> options)
    {
        string? Get(string key) => options.FirstOrDefault(kv => string.Equals(kv.Key.Trim(), key, StringComparison.OrdinalIgnoreCase)).Value;
        bool Has(string key) => options.Keys.Any(k => string.Equals(k.Trim(), key, StringComparison.OrdinalIgnoreCase));
        bool Flag(string key) => Has(key) && Get(key)?.Trim().ToLowerInvariant() is "" or null or "yes" or "1" or "true" or "on";
        bool? YesNo(string key) => Has(key) ? Get(key)?.Trim().ToLowerInvariant() is not ("no" or "0" or "false" or "off") : null;
        var align = Get("align")?.Trim().ToLowerInvariant() switch
        {
            "top" => WindowAlign.Top,
            "bottom" => WindowAlign.Bottom,
            "left" or "right" => WindowAlign.Right,
            _ => WindowAlign.Bottom,
        };
        return new MakeWindowOptions
        {
            Scrolling = YesNo("scrolling"),
            Internal = Flag("internal"),
            Align = align,
            Floating = Flag("floating"),
            Left = WindowCoordinate.Parse(Get("left")),
            Top = WindowCoordinate.Parse(Get("top")),
            Width = WindowCoordinate.Parse(Get("width")),
            Height = WindowCoordinate.Parse(Get("height")),
            Title = Get("title") is { Length: > 0 } title ? title.Trim().Trim('"') : null,
            Persistent = Flag("persistant") || Flag("persistent"),
            Force = Flag("force"),
        };
    }

    /// <summary>
    /// The floating window's bounds in screen pixels: the screen's working area (<paramref name="screenX"/>…) and the
    /// output font's character size resolve percentages and characters; a missing size is the default size.
    /// </summary>
    public WindowBounds Bounds(double screenX, double screenY, double screenWidth, double screenHeight, double charWidth, double charHeight,
        double defaultWidth = 520, double defaultHeight = 320)
    {
        var width = Width?.Resolve(screenWidth, charWidth) ?? defaultWidth;
        var height = Height?.Resolve(screenHeight, charHeight) ?? defaultHeight;
        var placed = Left is not null || Top is not null; // one given: the other is the screen's edge
        return new WindowBounds
        {
            X = placed ? screenX + (Left?.Resolve(screenWidth, charWidth) ?? 0) : double.NaN,
            Y = placed ? screenY + (Top?.Resolve(screenHeight, charHeight) ?? 0) : double.NaN,
            Width = Math.Max(80, width),
            Height = Math.Max(40, height),
        };
    }
}
