using AzMud.Core.Model;
using AzMud.Mapper.Editing;
using AzMud.Mapper.Model;
using Avalonia;

namespace AzMud.App.ViewModels;

/// <summary>
/// The commands of cMUD's room menu (right-click a room; <c>Views/MapPanel.RoomItems</c> lays it out in cMUD's order):
/// Set Current Position, Center; Cut, Copy, Paste; Speedwalk to room, Save path to room, Highlight path; Add to
/// favorites, Set portal, Merge rooms, Execute Room Script, Delete Room; Label ▸; azMUD's Edit ▸ (No Portal, No Recall
/// among them); Properties. The ones that change the map (Cut, Paste, Set portal, Merge rooms, Delete Room, Label, the
/// flags) need Edit map (<see cref="CanEditMap"/>).
/// </summary>
public sealed partial class MapperViewModel
{
    private IReadOnlyList<int> _roomClipboard = [];
    private bool _clipboardIsCut;

    /// <summary>Center: shows the room in the middle of the view (the view stops following the current room).</summary>
    public void CenterOnRoom(int roomId)
    {
        if (_map?.Database.GetRoom(roomId) is null) return;
        View.PauseFollow();
        View.CenterOnRoom(roomId);
        View.Select(roomId);
    }

    /// <summary>Rooms are on the room clipboard (Paste is offered).</summary>
    public bool HasRoomClipboard => _roomClipboard.Any(id => _map?.Database.GetRoom(id) is not null);

    /// <summary>
    /// Copy: the room (or the selection it is in) goes on the map's room clipboard; Paste makes copies of it. Copy does not
    /// change the map, so it works with the map locked.
    /// </summary>
    public int CopyRooms(int roomId) => Clip(roomId, cut: false);

    /// <summary>Cut (Edit map): the room (or the selection) goes on the room clipboard; Paste moves it to where it is pasted.</summary>
    public int CutRooms(int roomId)
    {
        if (!CanEditMap) return Locked(0);
        return Clip(roomId, cut: true);
    }

    private int Clip(int roomId, bool cut)
    {
        if (_map?.Database.GetRoom(roomId) is null) return 0;
        var rooms = TargetRooms(roomId).ToList();
        rooms.Remove(roomId);
        rooms.Insert(0, roomId); // the room clicked is the one placed where the rooms are pasted
        _roomClipboard = rooms;
        _clipboardIsCut = cut;
        ActionText = $"{(rooms.Count == 1 ? RoomTitle(roomId) : $"{rooms.Count} rooms")} {(cut ? "cut" : "copied")}: right-click where they go › Paste.";
        OnPropertyChanged(nameof(HasRoomClipboard));
        return rooms.Count;
    }

    /// <summary>
    /// Paste (Edit map) at a map position on the displayed zone and level (snapped to the grid): cut rooms move there, copied
    /// rooms are copied there with the links between them (<see cref="MapEditor.CopyRooms"/>). One undo step. Returns how
    /// many rooms were placed.
    /// </summary>
    public int PasteRooms(Point mapPosition)
    {
        if (!CanEditMap) return Locked(0);
        var rooms = _roomClipboard.Where(id => _map!.Database.GetRoom(id) is not null).ToList();
        if (rooms.Count == 0 || View.Zone is not { } zone)
        {
            ActionText = "Nothing to paste: Copy or Cut rooms first.";
            return 0;
        }
        var (x, y) = View.Snap(mapPosition);
        if (_clipboardIsCut)
        {
            _map!.Editor.PlaceRooms(rooms, zone.Id, x, y, View.Level);
            _roomClipboard = []; // cut rooms are pasted once
            OnPropertyChanged(nameof(HasRoomClipboard));
            View.Select(rooms[0]);
            ActionText = rooms.Count == 1 ? $"{RoomTitle(rooms[0])} moved." : $"{rooms.Count} rooms moved.";
            return rooms.Count;
        }
        var copies = _map!.Editor.CopyRooms(rooms, zone.Id, x, y, View.Level);
        if (copies.Count > 0) View.Select(copies[0].Id);
        ActionText = copies.Count == 1 ? $"{RoomTitle(copies[0].Id)} copied." : $"{copies.Count} rooms copied.";
        return copies.Count;
    }

    /// <summary>Highlight path: the shortest path from the current room to the room is highlighted (<c>#PATHHIGH</c>).</summary>
    public bool HighlightPathTo(int roomId)
    {
        if (_map is null || _map.CurrentRoomId < 0 || _map.FindPathRooms(_map.CurrentRoomId, roomId) is not { Count: > 0 } rooms)
        {
            ActionText = _map?.CurrentRoomId < 0 ? "The current room is not known." : "There is no path to that room.";
            return false;
        }
        _map.HighlightPath(rooms);
        ActionText = $"Path to {RoomTitle(roomId)}: {rooms.Count - 1} steps.";
        return true;
    }

    /// <summary>
    /// Save path to room: asks for a name and saves the speedwalk from the current room to the room as a path of the session
    /// (<c>#PATH name</c>, walked with <c>.name</c>). It is a setting of the session, not a change to the map.
    /// </summary>
    public async Task<PathSetting?> SavePathToRoomAsync(int roomId)
    {
        if (_map is null || _mapper is null || Dialogs is null) return null;
        if (_map.CurrentRoomId < 0 || _map.GetSpeedwalk(_map.CurrentRoomId, roomId) is not { Length: > 0 } walk)
        {
            ActionText = _map.CurrentRoomId < 0 ? "The current room is not known." : "There is no path to that room.";
            return null;
        }
        var title = RoomTitle(roomId);
        var suggested = new string(title.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        var name = (await Dialogs.PromptTextAsync("Save Path to Room", $"Name of the path to {title} ({walk}):", suggested))?.Trim();
        if (string.IsNullOrEmpty(name)) return null;
        var profile = _mapper.Profile;
        var path = profile.All<PathSetting>().FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (path is null)
        {
            path = new PathSetting { Name = name };
            profile.Root.Add(path);
        }
        path.Speedwalk = walk;
        _mapper.Client?.NotifySettingsChanged(path);
        SaveProfile?.Invoke();
        ActionText = $"Path {name} saved ({walk}).";
        return path;
    }

    /// <summary>Set portal (Edit map): asks for the portal's command and makes it lead to the room (<c>#PORTAL</c>).</summary>
    public async Task<MapPortal?> SetPortalAsync(int roomId)
    {
        if (!CanEditMap) return Locked<MapPortal?>(null);
        if (_map?.Database.GetRoom(roomId) is null || Dialogs is null) return null;
        var command = (await Dialogs.PromptTextAsync("Set Portal", $"The command that leads from anywhere to {RoomTitle(roomId)} (a recall spell, a portal):", ""))?.Trim();
        if (string.IsNullOrEmpty(command) || !CanEditMap) return null;
        var portal = _map.Editor.SetPortal(command, roomId);
        ActionText = $"Portal {command} leads to {RoomTitle(roomId)}.";
        return portal;
    }

    /// <summary>
    /// Label ▸ (Edit map): where the room's name is drawn: none, beside one of its eight sides, or in its middle
    /// (<see cref="MapDir.Other"/>, which azMUD draws centred; INFERRED for cMUD's Middle). The selection's rooms too.
    /// </summary>
    public bool SetLabelPosition(int roomId, MapDir position)
    {
        if (!CanEditMap) return Locked(false);
        if (_map?.Database.GetRoom(roomId) is null) return false;
        using (_map.Editor.Group("Label position"))
            foreach (var id in TargetRooms(roomId))
                if (_map.Database.GetRoom(id) is { } room) _map.Editor.SetProperty(room, nameof(MapRoom.LabelDir), position);
        return true;
    }

    /// <summary>The label positions of the Label ▸ menu, in cMUD's order (None, the eight sides, Middle).</summary>
    public static IReadOnlyList<(string Text, MapDir Position)> LabelPositions { get; } =
    [
        ("None", MapDir.None),
        ("N", MapDir.North), ("NE", MapDir.NorthEast), ("E", MapDir.East), ("SE", MapDir.SouthEast),
        ("S", MapDir.South), ("SW", MapDir.SouthWest), ("W", MapDir.West), ("NW", MapDir.NorthWest),
        ("Middle", MapDir.Other),
    ];

    /// <summary>
    /// Edit ▸ No Portal / No Recall is ticked: every room it applies to (<see cref="TargetRooms"/>) blocks portals of
    /// <paramref name="type"/> (<see cref="RoomTravelFlags"/>).
    /// </summary>
    public bool HasTravelFlag(int roomId, PortalType type)
    {
        if (_map is null) return false;
        var rooms = TargetRooms(roomId).Select(_map.Database.GetRoom).OfType<MapRoom>().ToList();
        return rooms.Count > 0 && rooms.All(r => RoomTravelFlags.Blocks(r.UserString, type));
    }

    /// <summary>
    /// Edit ▸ No Portal / No Recall (Edit map): sets the flag on the room and the selection's rooms, or clears it when they
    /// all have it, as one undo step. The flags are words in the room's flags (<c>UserStr</c>, <c>%roomflags</c>, as cMUD
    /// and scripts see them): setting adds <c>NoPortal</c> / <c>NoRecall</c> and keeps the rest; clearing removes the word,
    /// and asks first when it is a bracketed form (<c>NoPortal(home)</c>), whose command the player's scripts may use.
    /// </summary>
    public async Task<bool> ToggleTravelFlagAsync(int roomId, PortalType type)
    {
        if (!CanEditMap) return Locked(false);
        if (_map is null) return false;
        var rooms = TargetRooms(roomId).Select(_map.Database.GetRoom).OfType<MapRoom>().ToList();
        if (rooms.Count == 0) return false;
        var on = !rooms.All(r => RoomTravelFlags.Blocks(r.UserString, type));
        var recall = type == PortalType.Recall;
        if (!on)
        {
            var bracketed = rooms.SelectMany(r => RoomTravelFlags.BracketedTokens(r.UserString, recall)).Distinct().ToList();
            if (bracketed.Count > 0 && Dialogs is not null &&
                !await Dialogs.ConfirmAsync(TravelFlagName(type), ClearBracketedQuestion(type, bracketed), "Clear")) return false;
            if (!CanEditMap) return Locked(false);
        }
        var name = TravelFlagName(type);
        using (_map.Editor.Group(on ? name : "Clear " + name))
            foreach (var room in rooms)
            {
                var flags = recall ? RoomTravelFlags.SetNoRecall(room.UserString, on) : RoomTravelFlags.SetNoPortal(room.UserString, on);
                if (flags != room.UserString) _map.Editor.SetProperty(room, nameof(MapRoom.UserString), flags);
            }
        var what = rooms.Count == 1 ? RoomTitle(rooms[0].Id) : $"{rooms.Count} rooms";
        ActionText = on ? $"{what}: {name}." : $"{what}: {name} cleared.";
        return true;
    }

    /// <summary>The room (and the selection's rooms) are all Maze rooms.</summary>
    public bool HasMaze(int roomId)
    {
        if (_map is null) return false;
        var rooms = TargetRooms(roomId).Select(_map.Database.GetRoom).OfType<MapRoom>().ToList();
        return rooms.Count > 0 && rooms.All(r => r.IsMaze);
    }

    /// <summary>
    /// Edit ▸ Maze (Edit map): marks the room and the selection's rooms as part of a maze (a <c>Maze</c> word in their
    /// flags, <c>%roomflags</c>), or clears it when they all have it, as one undo step.
    /// </summary>
    public bool ToggleMaze(int roomId)
    {
        if (!CanEditMap) return Locked(false);
        if (_map is null) return false;
        var rooms = TargetRooms(roomId).Select(_map.Database.GetRoom).OfType<MapRoom>().ToList();
        if (rooms.Count == 0) return false;
        var on = !rooms.All(r => r.IsMaze);
        using (_map.Editor.Group(on ? "Maze" : "Clear Maze"))
            foreach (var room in rooms)
            {
                var flags = RoomTravelFlags.SetMaze(room.UserString, on);
                if (flags != room.UserString) _map.Editor.SetProperty(room, nameof(MapRoom.UserString), flags);
            }
        var what = rooms.Count == 1 ? RoomTitle(rooms[0].Id) : $"{rooms.Count} rooms";
        ActionText = on ? $"{what}: Maze." : $"{what}: Maze cleared.";
        return true;
    }

    /// <summary>"No Portal" or "No Recall".</summary>
    internal static string TravelFlagName(PortalType type) => type == PortalType.Recall ? "No Recall" : "No Portal";

    /// <summary>The question asked before a bracketed No Portal / No Recall word (<c>NoPortal(home)</c>) is removed.</summary>
    internal static string ClearBracketedQuestion(PortalType type, IReadOnlyList<string> tokens) =>
        $"Clearing {TravelFlagName(type)} removes {string.Join(", ", tokens.Select(t => "“" + t + "”"))} from the room's flags " +
        "(%roomflags). The command in brackets may be used by your scripts. Clear it?";

    private T Locked<T>(T result)
    {
        ActionText = MapLockedException.DefaultMessage;
        return result;
    }
}
