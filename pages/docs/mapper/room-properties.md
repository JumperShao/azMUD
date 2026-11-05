# Room properties

Room Properties shows everything the map knows about one room and lets you change it. Open it with:

* **Edit › Room Properties…** or ++ctrl+p++ (the selected room, else the current room);
* the **Room properties** toolbar button;
* double-clicking a room in Edit map mode;
* a room's right-click menu › **Properties**, or a link's **Properties**, which opens the Exits page on that link;
* **Tools › Room Properties…**, or **Tools › Room Properties Pane** to dock it as a pane of the session.

![Room Properties on the Description page](../images/shots/room-properties.png){ .shot }
*Room Properties: the Description page, with the compass at the bottom.*

## How it behaves

* **Changes are saved as you make them.** There is no OK, Apply or Cancel. A typed field is written a moment after you stop typing, so a word is one undo step. A choice such as a check box, a room type or a swatch is written at once.
* **Each change is one undo step**, called "Room properties". The map's Undo takes it back.
* **It is not modal.** One window serves the whole map. Click another room on the map and the window shows that room. Click a link and it shows the link's room on its Exits page.
* **It needs Edit map.** With Edit map off, the window is read-only.
* A change made elsewhere, by a script or by Undo, shows at once, except in a field you are typing in. If the room is deleted, the window closes.
* A field that is not valid, such as a vnum that is not a number, is not written. The status bar says why.

The six pages are the icon tabs down the right. The status bar at the bottom shows the map's name and a hint for whatever the pointer is over.

## Description

* **Name** is the room's name as the MUD shows it ([[%roomname]]).
* **Short name** (the ID) is the label drawn on the map, and an ID that [[#WALK]] and [[%roomid]] accept in place of a number.
* **Description** is the room's description ([[%roomdesc]]).
* **Notes** are your own notes about the room ([[%roomnote]]): what it holds, who is there.
* **Key** is the room's number in the map. It is not the MUD's number.
* The **compass**: each arrow shows the neighbouring room in that direction, and the centre shows the room you are in. **Go to** opens a neighbour. The Room Properties Pane has the same compass, and its buttons send the moves to the MUD.

## Exits

The list shows each of the room's links: **TO**, **DIR**, **DIRTO** and **NAME**. Select one to edit it. **From** and **To** show the two rooms.

* **+** adds an unexplored exit. Pick its direction on the **From** compass. The delete button deletes the link, both halves.
* **Go to** opens the room the link leads to.
* **Leaves by** and **Arrives at** are two compasses. The first is the side this room's link leaves by, the second the side of the other room it arrives at. The other half of a two-way link follows.
* **Normal** or **One-way**: a two-way link, or one with no way back.
* **Door** marks the link as a door, and the box beside it holds the door's name (the `%2` of the door script). Giving it a name makes the link a door. **Door Locked** draws it as a locked door.
* **Draw Link** draws the line. With it off, only a stub and the label are drawn at each end, which suits a link across the map.
* **Label** is drawn next to the link's stubs when Draw Link is off.
* **Tested** says the link has been walked. Untested links draw dashed when **Show untested links as gray** is on.
* **Name** is the command that crosses the link, in place of its direction. See [Exits with their own commands](links-doors-portals.md#exits-with-their-own-commands).
* **Kind** is the link's [link kind](links-doors-portals.md#link-kinds).

The kind, door name, label and Draw Link are set on both halves, as the link menu does.

**Null Link** is shown disabled. azMUD does not store it yet.

## Appearance

* **Room type** is the room's [type](room-types.md): its default colour, and what [[%roomtype]] returns.
* **Width** and **Height** set the room's size in map units. 0 uses the zone's room size.
* **Fill colour** colours this room. Pick a standard swatch or type `#RRGGBB`. Empty means the room type's colour, then the map's room colour.
* **Label position** is a small rose: choose a side or the middle for the room's label, or the centre of the rose for no label.

## Other

![Room Properties on the Other page: cost, Do Not Enter, No Portal, No Recall, Maze, Pause and Force Entry](../images/shots/room-properties-other.png){ .shot }
*The Other page holds the cost and the flags that change how paths and walks treat the room.*

| Field | What it does |
|---|---|
| **VNum** | The room's number on the MUD ([[%roomvnum]]) |
| **UserInt** | A number of your own ([[%roomint]]) |
| **Cost** | What entering the room costs the path finder. 0 counts as 1. See [Costs](walking.md#costs-and-do-not-enter) |
| **Do Not Enter** | Paths avoid the room unless it is where they are going. Stored as the room's cost, as cMUD does |
| **UserStr** | A text of your own ([[%roomflags]]) |
| **No Portal** | Paths use no portal items from this room |
| **No Recall** | Paths use no recall or home from this room |
| **Maze** | Part of a maze. See [Mazes](walking.md#mazes) |
| **Hint** | The room's tooltip on the map |
| **Reload Room Name**, **Reload Room Description**, **Reload Room Exits** | In Map mode, load that part again from the MUD the next time you enter the room, once |
| **MUD Room Number** | The vnum is the MUD's own |
| **Pause when speedwalking** | A walk that reaches this room pauses. See [Pause rooms](walking.md#pause-rooms) |
| **Force entry into this room** | A move into this room is accepted without checking the MUD's output |

**No Portal**, **No Recall** and **Maze** are words in the **UserStr** text: `NoPortal`, `NoRecall` and `Maze`. Ticking one adds the word and keeps the rest of the string; unticking removes it. This is so that cMUD and your own scripts see the same flags. Unticking a bracketed form such as `NoPortal(home)` asks first, as a script may use the bracketed part. The words are matched in any case, and may be separated by spaces, commas or semicolons.

The three flags are also in a room's right-click menu under **Edit**, and apply to every selected room when the room is in the selection. They are ticked when every room has the flag; click to clear.

**Force entry** is for rooms the mapper cannot recognise by their text, such as a dark room or a room that gives no output. The mapper moves the marker as soon as the move is queued instead of waiting for room data. Room text that then arrives without a queued move is taken as that room's even if the name differs. A move along an unexplored stub still waits, as the destination is not known.

**Generate Name from Desc**, **Room Name at beginning of line** and **Room Name at end of line** are shown disabled. azMUD does not store them yet.

## Contents

The Contents page lists the objects of cMUD's Database module that are in the room ([[%roomcontents]]). azMUD has no Database module yet, so it lists them by their reference and lets you delete them and move them up and down. **Add** is disabled.

## Script

A room can run a script when you enter it. cMUD 3 keeps it in a folder of settings named for the room. Entering the room switches the folder on and runs its `OnEnable` script, and leaving it switches the folder off (`OnDisable`). Triggers, aliases and buttons stored in the folder are only active in that room.

The Script page shows the room's script read-only. **Edit Scripts for This Room** closes the window and opens the folder in the Settings editor, making it when it does not exist. In the map, **Edit Room Script…** in the room menu does the same, and **Execute Room Script** runs the script without entering the room.

Old zMUD and cMUD 2 maps keep room scripts in the room itself. azMUD copies them into room folders when it opens the map, and leaves the originals alone.

The room's script runs before the `onRoomEnter` event. See [Scripting the mapper](scripting.md#events).
