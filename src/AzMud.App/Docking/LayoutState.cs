using System.Text.Json;
using System.Text.Json.Serialization;
using AzMud.App.Services;
using AzMud.Core.Model;

namespace AzMud.App.Docking;

/// <summary>
/// A session tab's saved dock layout (<c>sessions/&lt;session&gt;/layout.json</c>): the dock tree of the main window, the
/// floating windows with their positions and sizes, which tools were closed on purpose and where floating tools were
/// when they were closed. Tools are referred to by id (<see cref="ToolIds"/>), so the file does not depend on Dock's
/// types and survives Dock upgrades. Unknown ids are skipped when it is applied.
/// </summary>
public sealed class LayoutState
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;

    /// <summary>The main window's dock tree.</summary>
    public LayoutNode? Root { get; set; }

    /// <summary>Floating windows.</summary>
    public List<FloatingWindowState> Windows { get; set; } = [];

    /// <summary>Tools the user closed that would otherwise open by themselves (the status strip, the button bar).</summary>
    public List<string> Closed { get; set; } = [];

    /// <summary>The last floating bounds of tools that were floating when they were closed: they reopen floating there.</summary>
    public Dictionary<string, WindowBounds> FloatingWhenClosed { get; set; } = [];

    /// <summary>The name a layout was saved under (Layout › Save Layout As…); null for a session's own layout.</summary>
    public string? Name { get; set; }

    /// <summary>
    /// The session was in a window of its own (torn off the main window's tabs), there; null when it was a tab of the main
    /// window. It opens in that window again when it is opened.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SessionWindowState? SessionWindow { get; set; }
}

/// <summary>A session's own window: its bounds (screen pixels for the position, DIPs for the size) and whether it was maximised.</summary>
public sealed class SessionWindowState
{
    public WindowBounds Bounds { get; set; } = new();

    /// <summary>"normal" (null) or "maximized".</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? State { get; set; }
}

/// <summary>A dock of the tree: a split (<see cref="Children"/>), a tool dock or the document dock (<see cref="Items"/>).</summary>
public sealed class LayoutNode
{
    public const string SplitType = "split";
    public const string ToolsType = "tools";
    public const string DocumentsType = "documents";

    /// <summary><see cref="SplitType"/>, <see cref="ToolsType"/> or <see cref="DocumentsType"/>.</summary>
    public string Type { get; set; } = ToolsType;

    public string? Id { get; set; }

    /// <summary>The share of the parent split (null: shared equally).</summary>
    public double? Proportion { get; set; }

    /// <summary>A split's direction: "horizontal" (side by side) or "vertical" (stacked).</summary>
    public string? Orientation { get; set; }

    /// <summary>A tool dock's edge: "left", "right", "top" or "bottom".</summary>
    public string? Alignment { get; set; }

    /// <summary>A split's docks.</summary>
    public List<LayoutNode>? Children { get; set; }

    /// <summary>The tools (or documents) of a dock, in tab order.</summary>
    public List<LayoutItem>? Items { get; set; }

    /// <summary>The id of the selected tab.</summary>
    public string? Active { get; set; }
}

/// <summary>A tool in a dock; <see cref="Pinned"/> tools are auto-hidden at that edge of the window.</summary>
public sealed class LayoutItem
{
    public string Id { get; set; } = "";

    /// <summary>A named window's name as scripts created it (the id is lower-case).</summary>
    public string? Name { get; set; }

    /// <summary>"left", "right", "top" or "bottom" when the tool is pinned (auto-hidden); null when shown in its dock.</summary>
    public string? Pinned { get; set; }
}

/// <summary>
/// A floating window: its bounds (screen pixels for the position, DIPs for the size, and whether it stays on top) and its
/// dock tree.
/// </summary>
public sealed class FloatingWindowState
{
    public WindowBounds Bounds { get; set; } = new();

    /// <summary>"normal" or "maximized".</summary>
    public string? State { get; set; }

    public LayoutNode? Root { get; set; }
}

public sealed class WindowBounds
{
    public double X { get; set; } = double.NaN;
    public double Y { get; set; } = double.NaN;
    public double Width { get; set; } = double.NaN;
    public double Height { get; set; } = double.NaN;

    /// <summary>
    /// The window stays on top of azMUD's other windows (cMUD's Stay on Top). Kept with the bounds, so a tool that was pinned
    /// on top floats on top again when it is floated again, reopened or restored.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool StayOnTop { get; set; }

    /// <summary>How opaque the window is (cMUD's Transparency, 0.2–1); null when it is opaque.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Opacity { get; set; }

    [JsonIgnore]
    public bool HasPosition => double.IsFinite(X) && double.IsFinite(Y);

    [JsonIgnore]
    public bool HasSize => double.IsFinite(Width) && double.IsFinite(Height) && Width > 0 && Height > 0;
}

/// <summary>
/// Reads and writes the session layouts (a file per session; tests use <see cref="MemoryLayoutStore"/>), the layouts saved
/// under a name for a session (Layout › Save Layout As…, Load Layout…) and the application-wide default layout that sessions
/// without a layout of their own start with (Layout › Save Layout as Default).
/// </summary>
public interface ILayoutStore
{
    /// <summary>The saved layout of <paramref name="profile"/>'s session, or null when there is none (or it cannot be read).</summary>
    LayoutState? Load(Profile profile);

    void Save(Profile profile, LayoutState layout);

    /// <summary>The names of the layouts saved for the session, in order.</summary>
    IReadOnlyList<string> NamedLayouts(Profile profile) => [];

    /// <summary>The session's layout called <paramref name="name"/> (any case), or null.</summary>
    LayoutState? LoadNamed(Profile profile, string name) => null;

    /// <summary>Saves the session's layout under a name (replacing one of that name).</summary>
    void SaveNamed(Profile profile, string name, LayoutState layout) { }

    /// <summary>Deletes a named layout of the session; false when there is none.</summary>
    bool DeleteNamed(Profile profile, string name) => false;

    /// <summary>The application-wide default layout, or null (azMUD's built-in layout is used).</summary>
    LayoutState? LoadDefault() => null;

    /// <summary>Saves the application-wide default layout; null removes it (back to azMUD's built-in layout).</summary>
    void SaveDefault(LayoutState? layout) { }
}

/// <summary>
/// The session's <c>layout.json</c> (<see cref="AppPaths.SessionLayoutFile"/>), its named layouts in
/// <c>sessions/&lt;session&gt;/layouts/&lt;name&gt;.json</c> and the default layout in <c>layouts/default.json</c> of the azMUD folder.
/// </summary>
public sealed class FileLayoutStore : ILayoutStore
{
    /// <summary>The folder of a session's named layouts.</summary>
    public static string NamedFolder(Profile profile) => Path.Combine(SessionFolders.PathsFor(profile).Directory, "layouts");

    /// <summary>The application-wide default layout file.</summary>
    public static string DefaultFile => Path.Combine(AppPaths.ConfigDirectory, "layouts", "default.json");

    public IReadOnlyList<string> NamedLayouts(Profile profile)
    {
        var folder = NamedFolder(profile);
        try
        {
            return Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder, "*.json").Select(f => ReadName(f) ?? Path.GetFileNameWithoutExtension(f))
                    .Order(StringComparer.OrdinalIgnoreCase).ToList()
                : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    public LayoutState? LoadNamed(Profile profile, string name) => Read(NamedFile(profile, name));

    public void SaveNamed(Profile profile, string name, LayoutState layout)
    {
        layout.Name = name.Trim();
        Write(NamedFile(profile, name), layout);
    }

    public bool DeleteNamed(Profile profile, string name)
    {
        var path = NamedFile(profile, name);
        try
        {
            if (!File.Exists(path)) return false;
            File.Delete(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    public LayoutState? LoadDefault() => Read(DefaultFile);

    public void SaveDefault(LayoutState? layout)
    {
        if (layout is not null)
        {
            Write(DefaultFile, layout);
            return;
        }
        try { File.Delete(DefaultFile); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static string NamedFile(Profile profile, string name) => AppPaths.ExistingEntry(NamedFolder(profile), AppPaths.SafeName(name.Trim()) + ".json");

    private static string? ReadName(string path) => Read(path)?.Name;

    private static LayoutState? Read(string path)
    {
        try
        {
            return File.Exists(path) ? LayoutSerializer.Deserialize(File.ReadAllText(path)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.WriteLine($"azMUD: could not read the layout {path}: {ex.Message}");
            return null;
        }
    }

    private static void Write(string path, LayoutState layout)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            AppPaths.WriteAllTextAtomic(path, LayoutSerializer.Serialize(layout));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.WriteLine($"azMUD: could not save the layout {path}: {ex.Message}");
        }
    }

    public LayoutState? Load(Profile profile)
    {
        var path = AppPaths.SessionLayoutFile(profile);
        try
        {
            return File.Exists(path) ? LayoutSerializer.Deserialize(File.ReadAllText(path)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.WriteLine($"azMUD: could not read the layout {path}: {ex.Message}");
            return null;
        }
    }

    public void Save(Profile profile, LayoutState layout)
    {
        var path = AppPaths.SessionLayoutFile(profile);
        try
        {
            AppPaths.WriteAllTextAtomic(path, LayoutSerializer.Serialize(layout));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.WriteLine($"azMUD: could not save the layout {path}: {ex.Message}");
        }
    }
}

/// <summary>Layouts kept in memory (tests), by profile name.</summary>
public sealed class MemoryLayoutStore : ILayoutStore
{
    private readonly Dictionary<string, string> _saved = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The saved JSON by profile name.</summary>
    public IReadOnlyDictionary<string, string> Saved => _saved;

    public LayoutState? Load(Profile profile) =>
        _saved.TryGetValue(profile.Name, out var json) ? LayoutSerializer.Deserialize(json) : null;

    public void Save(Profile profile, LayoutState layout) => _saved[profile.Name] = LayoutSerializer.Serialize(layout);

    private readonly Dictionary<(string Profile, string Name), string> _named = new();
    private string? _default;

    /// <summary>The application-wide default layout's JSON, or null.</summary>
    public string? DefaultJson => _default;

    public IReadOnlyList<string> NamedLayouts(Profile profile) =>
        _named.Keys.Where(k => string.Equals(k.Profile, profile.Name, StringComparison.OrdinalIgnoreCase)).Select(k => k.Name)
            .Order(StringComparer.OrdinalIgnoreCase).ToList();

    public LayoutState? LoadNamed(Profile profile, string name) =>
        _named.FirstOrDefault(kv => string.Equals(kv.Key.Profile, profile.Name, StringComparison.OrdinalIgnoreCase)
                                    && string.Equals(kv.Key.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)).Value is { } json
            ? LayoutSerializer.Deserialize(json) : null;

    public void SaveNamed(Profile profile, string name, LayoutState layout)
    {
        DeleteNamed(profile, name);
        layout.Name = name.Trim();
        _named[(profile.Name, name.Trim())] = LayoutSerializer.Serialize(layout);
    }

    public bool DeleteNamed(Profile profile, string name)
    {
        var key = _named.Keys.FirstOrDefault(k => string.Equals(k.Profile, profile.Name, StringComparison.OrdinalIgnoreCase)
                                                   && string.Equals(k.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
        return key.Name is not null && _named.Remove(key);
    }

    public LayoutState? LoadDefault() => _default is null ? null : LayoutSerializer.Deserialize(_default);

    public void SaveDefault(LayoutState? layout) => _default = layout is null ? null : LayoutSerializer.Serialize(layout);
}

public static class LayoutSerializer
{
    public static string Serialize(LayoutState layout) => JsonSerializer.Serialize(layout, LayoutJsonContext.Default.LayoutState);

    /// <summary>The layout in <paramref name="json"/>, or null when it is not a layout this version understands.</summary>
    public static LayoutState? Deserialize(string json)
    {
        try
        {
            var layout = JsonSerializer.Deserialize(json, LayoutJsonContext.Default.LayoutState);
            return layout is { Version: > 0 and <= LayoutState.CurrentVersion } ? layout : null;
        }
        catch (JsonException ex)
        {
            System.Diagnostics.Trace.WriteLine($"azMUD: ignoring an unreadable layout: {ex.Message}");
            return null;
        }
    }
}

/// <summary>Source-generated serializer metadata for the layout files (the published app is trimmed).</summary>
[JsonSourceGenerationOptions(WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(LayoutState))]
internal sealed partial class LayoutJsonContext : JsonSerializerContext;
