using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace AzMud.App.Services;

/// <summary>One of the app icons azMUD offers (Preferences › User Interface › Window options › App icon).</summary>
/// <param name="Id">The stored value of the <c>AppIcon</c> preference, and the asset's name (Assets/AppIcons/&lt;id&gt;.*).</param>
public sealed record AppIconChoice(string Id, string Name, string Description);

/// <summary>Where the picked icon goes besides the windows (macOS: the Dock, and the installed app's icon).</summary>
public interface IAppIconHost
{
    /// <summary>The running app's icon (the Dock); null puts back the installed one.</summary>
    void SetIcon(byte[]? png);

    /// <summary>
    /// The installed app's icon (Finder, Launchpad, the Dock while azMUD is not running), as Finder's Get Info sets it:
    /// <paramref name="png"/>, or the built-in icon again for null. With <paramref name="ifMissing"/> only when the app has
    /// no custom icon now (at start-up: an update replaced the app and took the custom icon with it). True when the
    /// installed app's icon changed.
    /// </summary>
    bool SetInstalledIcon(byte[]? png, bool ifMissing);
}

/// <summary>
/// The app icon someone picked (the <c>AppIcon</c> preference; first asked for by <see cref="Views.AppIconPickerWindow"/>).
/// The installed icon (Finder, the Start menu, shortcuts, the Dock while azMUD is not running) is built into the app and is
/// always <see cref="DefaultId"/>; the picked one is what the running app shows: every window's icon (the title bar and
/// the taskbar on Windows and Linux) and, through <see cref="Host"/>, the macOS Dock icon. On macOS the picked icon also
/// goes on the installed app as a custom icon, the way Finder's Get Info sets one: the app's signature stays valid (only
/// <c>codesign --strict</c> objects to the Finder flag), and the default icon removes it again.
/// <para>The icons are drawn by build/icon/IconRender, which writes Assets/AppIcons/&lt;id&gt;.ico (16-256 px, each size
/// drawn for it: the window icon on Windows) and &lt;id&gt;.png (512 px: the Dock, the window icon elsewhere, the picker).</para>
/// </summary>
public static class AppIcons
{
    /// <summary>The installed icon, and the one used until another is picked. Must match IconRender's DefaultId.</summary>
    public const string DefaultId = "soft";

    /// <summary>The application resource every window's icon binds to (App.axaml's Window style).</summary>
    public const string WindowIconResource = "AppWindowIcon";

    /// <summary>The choices, in the order the picker and Preferences show them (the same as IconRender's).</summary>
    public static IReadOnlyList<AppIconChoice> All { get; } =
    [
        new("classic", "Classic Refined", "The zMUD gold tile, refreshed."),
        new("soft", "Soft Terminal", "[azMUD] above a prompt, in soft navy and amber."),
        new("az", "[az]", "The az monogram in brackets."),
        new("prompt", "Prompt az", "az typed at the prompt, under lines of MUD output."),
        new("wave", "azMUD Wave", "The wordmark between two sweeping arcs."),
        new("terminalz", "Terminal Z", "A terminal window with a Z in front of it."),
    ];

    /// <summary>Where the Dock icon goes: the macOS Dock for the real app (set at start-up), null elsewhere and in tests.</summary>
    public static IAppIconHost? Host { get; set; }

    /// <summary>The icon in use (an id of <see cref="All"/>).</summary>
    public static string Current { get; private set; } = DefaultId;

    /// <summary>Raised after <see cref="Current"/> changed (the main window rebuilds its badged icons).</summary>
    public static event EventHandler? Changed;

    /// <summary>The choice with <paramref name="id"/>, or the default (Soft Terminal) for an unknown or empty id.</summary>
    public static AppIconChoice Find(string? id) =>
        All.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase)) ?? All.First(c => c.Id == DefaultId);

    /// <summary>The icon last put on the installed app (null: none yet in this run).</summary>
    private static string? _installed;

    /// <summary>
    /// Uses <paramref name="id"/>'s icon (the default's for an unknown id): the window icon resource, the open windows, the
    /// Dock and the installed app. What is already in use is not set again, unless <paramref name="force"/> (the first
    /// apply at start-up, when a picked icon goes back on the installed app only where it is missing: after an update).
    /// A <paramref name="preview"/> (the picker trying an icon) leaves the installed app as it is.
    /// </summary>
    public static void Apply(string? id, bool force = false, bool preview = false)
    {
        var choice = Find(id);
        var png = (byte[]?)null;
        if (force || choice.Id != Current)
        {
            Current = choice.Id;
            if (WindowIcon(choice.Id) is { } icon && Application.Current is { } app) app.Resources[WindowIconResource] = icon;
            png = Png(choice.Id);
            Host?.SetIcon(png);
            Changed?.Invoke(null, EventArgs.Empty);
        }
        if (preview || (!force && choice.Id == _installed)) return;
        _installed = choice.Id;
        // The default is the built-in icon: no custom icon on the installed app.
        Host?.SetInstalledIcon(choice.Id == DefaultId ? null : png ?? Png(choice.Id), ifMissing: force);
    }

    /// <summary>A window icon for <paramref name="id"/>: the multi-size .ico on Windows, the 512 px PNG elsewhere.</summary>
    public static WindowIcon? WindowIcon(string id)
    {
        try
        {
            using var stream = AssetLoader.Open(Asset(id, OperatingSystem.IsWindows() ? "ico" : "png"));
            return new WindowIcon(stream);
        }
        catch (Exception ex) when (ex is IOException or FileNotFoundException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>The 512 px picture of <paramref name="id"/>'s icon (the picker's, and the badged window icon's base).</summary>
    public static Bitmap? Picture(string id)
    {
        try
        {
            using var stream = AssetLoader.Open(Asset(id, "png"));
            return new Bitmap(stream);
        }
        catch (Exception ex) when (ex is IOException or FileNotFoundException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>The bytes of <paramref name="id"/>'s 512 px PNG, or null when it cannot be read.</summary>
    public static byte[]? Png(string id)
    {
        try
        {
            using var stream = AssetLoader.Open(Asset(id, "png"));
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        }
        catch (Exception ex) when (ex is IOException or FileNotFoundException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    private static Uri Asset(string id, string extension) => new($"avares://AzMud.App/Assets/AppIcons/{id}.{extension}");
}

/// <summary>The macOS Dock icon (<see cref="Views.MacWindows.SetApplicationIcon"/>).</summary>
internal sealed class MacAppIconHost : IAppIconHost
{
    public void SetIcon(byte[]? png) => Views.MacWindows.SetApplicationIcon(png);

    public bool SetInstalledIcon(byte[]? png, bool ifMissing) => Views.MacWindows.SetBundleIcon(png, ifMissing);
}
