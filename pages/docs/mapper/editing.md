# Editing the map

You can draw a map by hand, fix one the automapper made, or tidy one you imported. Everything on this page needs **Edit map** on. Without it, the editing commands are greyed out, with a hint that says why. Turn it on with the **Edit map** toggle on the toolbar, or by switching to [Map mode](#map-mode-automapping).

![The map in Edit map mode with the Draw toolbar and a room selected](../images/shots/map-edit.png){ .shot }
*Edit map on: the Draw toolbar appears, and the selected room shows its box.*

Every edit is one undo step, and scripts and the map share one undo stack. A whole drag, a whole move and a whole automapped step are each one step.

## Tools and selecting

The **Draw** toolbar has three tools, then undo, redo and delete.

| Tool | Does |
|---|---|
| **Select** | Selects, drags and links. This is the default. |
| **Room** | Click an empty spot on the grid to add a room. |
| **Text** | Click to add a label. |

* Click a room, link or label to select it. Hold ++shift++ to add to the selection.
* Drag on empty space to draw a selection box. If **Drag to Select Rooms** is off (View menu), dragging on empty space scrolls the map instead.
* Double-click a room to open its [Room Properties](room-properties.md). Double-click a label to edit its text.
* ++delete++ deletes the selection.
* Use the wheel, pinch or trackpad to zoom (or ++plus++ and ++minus++), the arrow keys to scroll, ++page-up++ and ++page-down++ to change level, and ++home++ to centre on the current room. ++esc++ clears the selection. Dragging empty space pans the map when Edit map is off, or when **Drag to Select Rooms** is off.

Rooms snap to the zone's grid. **View › Grid › Snap to Grid** turns this off, so rooms and bends round to whole map units instead.

## Creating and moving rooms

* **Add a room:** pick the **Room** tool and click an empty spot, or double-click an empty spot with the Select tool. **Edit › Add Room** switches to the Room tool. Right-click empty space › **Add Room Here** also works.
* **Move a room:** drag it. The whole selection moves with it, and any selected labels too. A drag always moves, it never links.
* **Rooms in another place:** see the Move dialog below.

Right-click empty space for **Add Room Here**, **Add Label Here…**, **Zone Properties…** and **Zone Script…**.

## Linking rooms

A link joins two rooms through an exit. Unexplored exits show as short stubs coming off a room.

* **Drag a stub** onto another room to link them. The link leaves by the stub's direction.
* **Alt-drag from a room's edge** to another room links them in the direction of that edge, for places where there is no stub to drag. The edge is the outer band of the room's box: the top is north, the corners are the diagonals. azMUD adds this to cMUD's way of linking.
* **Add Link** (Edit menu) links the two selected rooms both ways.
* **Link from …** in a room's **Edit** submenu links the selected room to the room you right-clicked.

New links are two-way unless you say otherwise. In Map mode the mapper makes links two-way unless the MUD's exit list omits the way back.

### The link menu

Right-click a link or a stub for its menu:

| Item | Does |
|---|---|
| **Delete link** (++delete++) | Deletes the link, both halves |
| **Relink Link** (++ctrl+r++) | Click the room the link should lead to next. A stub becomes a two-way link. ++esc++ cancels. |
| **One way** | Ticked when no link comes back. Click to make the link one-way, or to make a one-way link two-way. |
| **Door** | Ticked when the link is a door |
| **Add bend** / **Delete bend** | Add or remove a bend in the line |
| **Properties** (++ctrl+p++) | Opens the room's Exits page on that link |

The **Edit** submenu repeats these and adds **No Door / Door / Locked Door**, **Door Name…**, a one-way choice for each direction, and **Straighten Link**. Doors are explained in [Links, doors and portals](links-doors-portals.md#doors).

### Bends and ends

A selected link shows handles: circles for bends, squares for ends.

* Double-click a link, or use **Add bend**, to add a bend. Drag a bend to move it. It snaps to half the grid.
* Click a bend and press ++delete++ to remove it. **Straighten Link** removes them all.
* Drag the square at an end onto another room to move that end there. The link keeps its kind and door, and a two-way link's other half moves with it. Drop it on empty space and nothing changes.

## Deleting

* Select rooms and press ++delete++, or use **Delete** in the Edit menu or the room menu's **Delete Room**. Links from other rooms into a deleted room become unexplored stubs. The room's notes and favourites go with it.
* **Merge rooms** in a room's right-click menu (or **Edit › Merge Rooms**, ++ctrl+g++) folds the selected rooms into the room you right-clicked, or, if none are selected, the rooms stacked on its spot. Links, notes and favourites move to the kept room; duplicate stubs and links between the merged rooms are dropped. [[#MERGE]] does the same from a script.

Both are one undo step.

## Zones and levels

A map is made of **zones**, and each zone has levels, numbered up and down from 0. Rooms have a position in their zone: X, Y and level (Z). Up and down exits change the level by one.

* The zone row's drop-down switches zone. **Up zone** on the toolbar goes to the parent zone.
* **Lvl** with ▲ and ▼ (or ++page-up++ and ++page-down++) changes the level you view. With **Solid below** or **Solid above** (Map Preferences › Appearance › Colors), the neighbouring level is shaded.
* **Zone › New Zone…**, **Rename…** and **Delete Zone…**. Deleting asks first. The zone's rooms and labels go, child zones move up to its parent, and links from other zones become unexplored exits. It is one undo step.
* **Zone Properties…** (right-click empty space, or **⋯** on the zone row) edits the zone's name, parent zone, background colour, and grid spacing and colour.
* **Edit › Move Rooms to Zone…** moves the selected rooms to a zone you pick, or to **New Zone…**. In a room's right-click menu it is **Edit › Move to Zone**.
* **Zone › Zone Script…** opens the zone's script folder in the Settings editor. Entering the zone runs its script, and leaving it switches it off.
* **Zoom to Fit** and **Zone Overview** are in the drop-down beside **Zoom out** on the toolbar, and in the right-click menu of empty space.

Rooms keep their own coordinates per zone, so a link between zones shows as a stub carrying the other zone's name. Click it to go to that zone.

## Labels

Labels are text on the map itself.

* Use the **Text** tool and click, or right-click empty space › **Add Label Here…**, and type the text.
* Drag a label to move it. Double-click it (or right-click › **Edit Text…**) to change the text. Empty text deletes it. **Delete Label** removes it.

A room can also show its short name (or its name) as a label. The room menu's **Label** submenu, and Room Properties › Appearance, put it on one of the eight sides or in the middle.

## The Move dialog

**Edit › Move…** (++ctrl+m++) or a room's right-click **Edit › Move…** moves the selection, with its selected labels, by an amount.

* **dX**, **dY** and **dZ** are the east, south and level changes. A negative number goes west, north or down.
* The compass buttons add a step for you.
* **Use grid** counts dX and dY in grid steps. **Absolute** counts them in map units.
* **Apply** moves the rooms now and keeps the window open. **Undo** takes back the last Apply. **OK** applies and closes.

Links to rooms left behind on another level become stubs. The view then shows the level the rooms moved to.

## Copy, cut and paste

In a room's right-click menu:

* **Copy** puts the room, or the selection it is in, on the map's room clipboard. It does not change the map, so it works with Edit map off.
* **Cut** does the same, and needs Edit map.
* **Paste Here**, from a right-click on empty space (or **Paste** in a room's menu), drops copies at that spot, snapped to the grid. Copies keep the links between them. A cut is moved rather than copied, and pastes once.

Cut and paste need Edit map. A paste is one undo step.

## Undo

++ctrl+z++ undoes and ++ctrl+y++ redoes (++cmd+z++ and ++shift+cmd+z++ on macOS) while the map has focus. The Draw toolbar and the right-click menu of empty space have the same commands, and the tooltip says what the next undo would take back. Edits made by scripts are on the same stack.

## Map mode: automapping

In **Map** mode, a move into a place the map does not have creates a room. It needs Edit map on, which switching to Map mode turns on.

* The first room of an empty map is placed at 0,0.
* A new room goes one step from the previous room in the direction you moved, at twice the room size (240 map units by default). Up and down change the level by one. A non-standard exit uses the first free spot beside the room.
* If the spot is already occupied, the new room stacks on it, as cMUD does. Use **Merge Rooms** to clean up.
* The exits the room lists become stubs. If a GMCP exit points at a room the map already has, it is linked directly. Stubs of the previous room are reused.
* **Only autoconnect stub exits** (Map Preferences › Interface): a move to where a room of the same name already stands links to it, when its exit back is a stub or missing, rather than making a duplicate.
* **Always link to an existing room in that direction** links to whatever room is there, whatever its name.
* **Auto Connect** links a new room to its neighbours on the grid: **All directions**, **Not diagonals** or **None**. It never links up or down, and never works in Follow mode. **Only autoconnect using keypad** limits it to rooms you make with Keyboard Creation.
* Rooms made from the MUD's room numbers get the **MUD Room Number** flag.
* A failed move creates nothing. See [Failed moves](following.md#failed-moves).
* Entering a room flagged **Reload Room Name**, **Reload Room Description** or **Reload Room Exits** (Room Properties › Other) loads that part again from the MUD, once, then clears the flag. [[#LOOK]] sets and reloads all three.

Each automapping step is one undo step.

**Zone › Keyboard Creation** turns on a way to build a map without a MUD. In Map mode, with the map focused, the eight compass keys on the numeric keypad follow a link, or make a linked room in that direction. Nothing is sent to the MUD. There are no keys for up and down.

Scripts can create rooms as well: [[#MAKEROOM]], [[#MAP]], [[#MOVE]], [[#TELEPORT]] and the room functions all work with Edit map on. See [Scripting the mapper](scripting.md).
