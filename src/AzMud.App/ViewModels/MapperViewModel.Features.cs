using System.Collections.ObjectModel;
using AzMud.App.Mapping;
using AzMud.App.Services;
using AzMud.Core.Model;
using AzMud.Mapper.Model;
using AzMud.Mapper.UI;
using AzMud.ZScript;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>An entry of the map's Favourites (cMUD's favourites list, <c>FavTbl</c>): a favourite room or a folder.</summary>
public sealed record FavoriteItem(MapFavorite Favorite, int Depth, string RoomText)
{
    public string Name => Favorite.Name.Length > 0 ? Favorite.Name : Favorite.IsFolder ? "(folder)" : RoomText;

    public bool IsFolder => Favorite.IsFolder;

    /// <summary>Indented by depth, for a flat list.</summary>
    public string IndentedName => new string(' ', Depth * 3) + (IsFolder ? "▸ " : "") + Name;

    public override string ToString() => Name;
}

/// <summary>
/// The mapper's editing features beyond the map view: every location marker drawn (cMUD's <c>#LOCATION</c> markers in
/// their colours), Merge Rooms, favourite rooms (Add to Favourites, Show, Walk To Room, Rename, Remove, folders), the room
/// and zone scripts (Execute Room Script, Edit Room Script, Zone Script: the map object's folders in the package editor)
/// and exporting the shown zone as a PNG image.
/// </summary>
public sealed partial class MapperViewModel
{
    /// <summary>Opens a setting in the package editor (the room and zone folders); set by the session tab.</summary>
    public Func<SettingItem, bool>? EditSetting { get; set; }

    /// <summary>Asks where to save a file (title, suggested name, filters); set by the session tab.</summary>
    public Func<string, string, IReadOnlyList<FileFilter>, Task<string?>>? PickSaveFile { get; set; }

    /// <summary>What the last mapper action reported (merge, favourites, export); shown in the session's status bar.</summary>
    [ObservableProperty] public partial string ActionText { get; set; } = "";

    // ------------------------------------------------------------------ location markers

    /// <summary>
    /// Draws every enabled location marker of the session (<c>#LOCATION name room color</c>) on its room, in its colour.
    /// The session's own remembered location and the <c>#TRACK</c>ed marker are the current-room marker, so they are not
    /// drawn twice.
    /// </summary>
    public void RefreshLocations()
    {
        if (_map is null || _mapper is null)
        {
            if (View.Locations.Count > 0) View.Locations = [];
            return;
        }
        var tracked = (_mapper.Client?.GetEngine(ScriptLanguage.ZScript) as ZScriptEngine)?.TrackedLocation;
        var markers = new List<MapLocationMarker>();
        foreach (var loc in _mapper.Profile.Active<LocationSetting>())
        {
            if (string.Equals(loc.Name, SessionMapper.LocationName, StringComparison.OrdinalIgnoreCase)) continue;
            if (tracked is not null && string.Equals(loc.Name, tracked, StringComparison.OrdinalIgnoreCase)) continue;
            var room = _map.Locations.TryGetValue(loc.Name, out var r) ? r : loc.RoomId ?? -1;
            if (_map.Database.GetRoom(room) is null) continue;
            markers.Add(MapLocationMarker.FromRgb(loc.Name, room, loc.Color));
        }
        markers.AddRange(SessionMarkers()); // the other sessions on a shared map
        if (!markers.SequenceEqual(View.Locations)) View.Locations = markers;
    }

    /// <summary>The names of the markers on a room (the room's tooltip).</summary>
    public string LocationNamesAt(int roomId) => string.Join(", ", View.LocationsAt(roomId).Select(m => m.Name));

    // ------------------------------------------------------------------ Merge Rooms

    /// <summary>
    /// Merge Rooms (cMUD's Ctrl-G, <c>#MERGE</c>): the selected rooms, or else the rooms stacked on the room's position,
    /// are merged into <paramref name="roomId"/> (links, notes and favourites move to it; one undo step). Returns how many
    /// rooms were merged.
    /// </summary>
    public int MergeRooms(int roomId)
    {
        if (_map?.Database.GetRoom(roomId) is not { } room) return 0;
        if (!CanEditMap)
        {
            ActionText = AzMud.Mapper.Editing.MapLockedException.DefaultMessage;
            return 0;
        }
        var others = TargetRooms(roomId).Where(id => id != roomId).ToList();
        if (others.Count == 0)
            others = _map.Database.RoomsAt(room.ZoneId, room.X, room.Y, room.Z).Where(r => r.Id != roomId).Select(r => r.Id).ToList();
        if (others.Count == 0)
        {
            ActionText = "Nothing to merge: select the rooms to merge, or merge rooms stacked on one place.";
            return 0;
        }
        var current = _map.CurrentRoomId;
        var merged = _map.Editor.MergeRooms(roomId, others);
        if (others.Contains(current)) _mapper?.Teleport(roomId);
        View.Select(roomId);
        ActionText = merged == 1 ? "1 room merged." : $"{merged} rooms merged.";
        return merged;
    }

    /// <summary>The room menu offers Merge Rooms: a selection of several rooms, or rooms stacked on this one.</summary>
    public bool CanMergeRooms(int roomId)
    {
        if (_map?.Database.GetRoom(roomId) is not { } room || !CanEditMap) return false;
        return TargetRooms(roomId).Count > 1 || _map.Database.RoomsAt(room.ZoneId, room.X, room.Y, room.Z).Count(r => r.Id != roomId) > 0;
    }

    // ------------------------------------------------------------------ favourites

    /// <summary>The map's favourites in tree order (folders with their rooms below them).</summary>
    public ObservableCollection<FavoriteItem> Favorites { get; } = [];

    public bool HasFavorites => Favorites.Count > 0;

    private void RefreshFavorites()
    {
        Favorites.Clear();
        if (_map is not null)
            foreach (var (fav, depth) in _map.Database.FavoriteTree())
            {
                var room = fav.IsFolder ? null : _map.Database.GetRoom(fav.RoomId);
                Favorites.Add(new FavoriteItem(fav, depth, room is null ? "" : room.Name.Length > 0 ? room.Name : "Room " + room.Id));
            }
        OnPropertyChanged(nameof(HasFavorites));
    }

    /// <summary>"Add To Favorites" (room menu): asks for a name (the room's name by default) and adds the room.</summary>
    public async Task<MapFavorite?> AddToFavoritesAsync(int roomId)
    {
        if (_map?.Database.GetRoom(roomId) is not { } room || !RequireEditable()) return null;
        var name = room.Name.Length > 0 ? room.Name : "Room " + room.Id;
        if (Dialogs is not null)
        {
            var answer = await Dialogs.PromptTextAsync("Add to Favourites", "Name of the favourite room:", name);
            if (answer is null) return null;
            if (answer.Trim().Length > 0) name = answer.Trim();
        }
        var fav = _map.Editor.AddFavorite(roomId, name);
        ActionText = $"{name} added to the favourites.";
        return fav;
    }

    /// <summary>Favourites › New Folder…: a folder to sort favourites into.</summary>
    public async Task<MapFavorite?> AddFavoriteFolderAsync()
    {
        if (_map is null || Dialogs is null || !RequireEditable()) return null;
        var name = await Dialogs.PromptTextAsync("New Folder", "Name of the favourites folder:", "");
        return name is { Length: > 0 } && name.Trim().Length > 0 ? _map.Editor.AddFavoriteFolder(name.Trim()) : null;
    }

    /// <summary>Centres the map on a favourite room (switching zone and level) and selects it.</summary>
    [RelayCommand]
    public void ShowFavorite(FavoriteItem? item)
    {
        if (item is null || item.IsFolder || _map?.Database.GetRoom(item.Favorite.RoomId) is null) return;
        View.PauseFollow();
        View.CenterOnRoom(item.Favorite.RoomId);
        View.Select(item.Favorite.RoomId);
    }

    /// <summary>Walk To Room (cMUD: double-click a favourite).</summary>
    [RelayCommand]
    public void WalkToFavorite(FavoriteItem? item)
    {
        if (item is not null && !item.IsFolder) WalkTo(item.Favorite.RoomId);
    }

    /// <summary>Rename (the favourite's context menu).</summary>
    public async Task<bool> RenameFavoriteAsync(FavoriteItem? item)
    {
        if (item is null || _map is null || Dialogs is null || !RequireEditable()) return false;
        var name = await Dialogs.PromptTextAsync("Rename Favourite", "New name:", item.Name);
        return name is { Length: > 0 } && name.Trim().Length > 0 && _map.Editor.RenameFavorite(item.Favorite.Id, name.Trim());
    }

    /// <summary>Removes a favourite (a folder's entries move up to its parent).</summary>
    [RelayCommand]
    public void RemoveFavorite(FavoriteItem? item)
    {
        if (item is null || _map is null || !RequireEditable()) return;
        _map.Editor.RemoveFavorite(item.Favorite.Id);
        ActionText = $"{item.Name} removed from the favourites.";
    }

    // ------------------------------------------------------------------ room and zone scripts

    /// <summary>Execute Room Script (cMUD's room menu): runs the room's script without entering it.</summary>
    public bool ExecuteRoomScript(int roomId)
    {
        var ran = _mapper?.ExecuteRoomScript(roomId) == true;
        ActionText = ran ? "Room script run." : "The room has no script (Room Properties › Text, or Edit Room Script).";
        return ran;
    }

    /// <summary>Edit Room Script: the room's folder in the map object, in the package editor (created when missing).</summary>
    public bool EditRoomScript(int roomId) => _mapper?.RoomScriptFolder(roomId) is { } folder && EditSetting?.Invoke(folder) == true;

    /// <summary>Zone Script (cMUD 3.10's Zone menu): the zone's folder in the map object, in the package editor.</summary>
    public bool EditZoneScript(int? zoneId = null) =>
        _mapper?.ZoneScriptFolder(zoneId ?? View.ZoneId) is { } folder && EditSetting?.Invoke(folder) == true;

    [RelayCommand]
    private void EditZoneScriptOfView() => EditZoneScript();

    // ------------------------------------------------------------------ image export

    /// <summary>
    /// Tools › Map › Export Map Image…: the shown zone and level as a PNG, with the view's colours, the current room and the
    /// location markers (<see cref="MapImageExporter.RenderZoneToPng(MapViewModel, string, double?, int)"/>).
    /// </summary>
    [RelayCommand]
    public async Task<string?> ExportImageAsync()
    {
        if (_map is null || View.Zone is not { } zone || PickSaveFile is null)
        {
            ActionText = "Open a map to export an image of it.";
            return null;
        }
        var name = zone.Name.Length > 0 ? zone.Name : "map";
        foreach (var bad in Path.GetInvalidFileNameChars()) name = name.Replace(bad, '_');
        var path = await PickSaveFile("Export Map Image", $"{name} (level {View.Level}).png", [new FileFilter("PNG image", "*.png")]);
        return path is null ? null : ExportImage(path);
    }

    /// <summary>
    /// Prints an HTML page through the platform (the system print dialog on macOS, the browser elsewhere); the session tab
    /// hands it File › Print's path (<see cref="Services.IWindowService.PrintHtmlAsync"/>).
    /// </summary>
    public Func<string, string, AzMud.Core.Text.RgbColor?, Task<string>>? PrintHtml { get; set; }

    /// <summary>The widest a printed map image is, in points (a page's printable width, A4 or Letter with margins).</summary>
    public const double PrintWidth = 520;

    /// <summary>
    /// File › Print (cMUD's mapper File › Print): the shown zone and level rendered as an image, as Export Map Image does,
    /// on a page with the zone's name and level, to the system print dialog (the output's print path, File › Print). The
    /// image fits the page's width; its colours are the view's, and the page is the map's background.
    /// Returns what happened, or null when there was nothing to print.
    /// </summary>
    public async Task<string?> PrintMapAsync()
    {
        if (_map is null || View.Zone is not { } zone || PrintHtml is null)
        {
            ActionText = "Open a map to print it.";
            return null;
        }
        var name = zone.Name.Length > 0 ? zone.Name : "Zone " + zone.Id;
        var file = Path.Combine(Path.GetTempPath(), $"azmud-map-print-{Guid.NewGuid():N}.png");
        string html;
        try
        {
            MapImageExporter.RenderZoneToPng(View, file, maxSize: 3000);
            html = MapPrintPage(name, View.Level, await File.ReadAllBytesAsync(file), View.Settings.Background);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            ActionText = "The map could not be printed: " + ex.Message;
            return null;
        }
        finally
        {
            try { File.Delete(file); }
            catch (IOException) { }
        }
        var bg = View.Settings.Background;
        ActionText = await PrintHtml(html, $"{name} (level {View.Level})", new AzMud.Core.Text.RgbColor(bg.R, bg.G, bg.B));
        return ActionText;
    }

    /// <summary>The page File › Print prints: a title line and the map image (a data URI, scaled to <see cref="PrintWidth"/>).</summary>
    public static string MapPrintPage(string zone, int level, byte[] png, Avalonia.Media.Color background)
    {
        int width = 0, height = 0;
        if (png.Length >= 24) // the PNG header's IHDR width and height (big-endian)
        {
            width = png[16] << 24 | png[17] << 16 | png[18] << 8 | png[19];
            height = png[20] << 24 | png[21] << 16 | png[22] << 8 | png[23];
        }
        var scale = width > PrintWidth ? PrintWidth / width : 1;
        var w = Math.Max(1, (int)Math.Round(width * scale));
        var h = Math.Max(1, (int)Math.Round(height * scale));
        var luminance = 0.299 * background.R + 0.587 * background.G + 0.114 * background.B;
        var text = luminance < 128 ? "#E6E6E6" : "#202020";
        var bg = $"#{background.R:X2}{background.G:X2}{background.B:X2}";
        var title = System.Net.WebUtility.HtmlEncode($"{zone} — level {level}");
        return "<!DOCTYPE html>\n<html><head><meta charset=\"utf-8\"><title>" + title + "</title></head>\n" +
               $"<body style=\"background:{bg};color:{text};font-family:-apple-system,Helvetica,Arial,sans-serif\">\n" +
               $"<p style=\"font-size:11pt;font-weight:bold;margin:0 0 6pt 0\">{title}</p>\n" +
               $"<img src=\"data:image/png;base64,{Convert.ToBase64String(png)}\" width=\"{w}\" height=\"{h}\" alt=\"{title}\">\n" +
               "</body></html>\n";
    }

    /// <summary>Writes the shown zone and level to <paramref name="path"/> as PNG; returns the path, or null on failure.</summary>
    public string? ExportImage(string path)
    {
        if (_map is null || View.Zone is null) return null;
        if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) path += ".png";
        try
        {
            MapImageExporter.RenderZoneToPng(View, path);
            ActionText = $"Map image saved to {path}.";
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            ActionText = "The map image was not saved: " + ex.Message;
            return null;
        }
    }
}
