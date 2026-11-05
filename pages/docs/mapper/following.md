# Following you

In **Follow** mode the mapper keeps the marker on your room without changing the map. In **Map** mode it does the same and adds rooms it has not seen. This page explains how it decides where you are, and what to do when it gets that wrong.

## How a move is tracked

Every command you send is checked against the session's directions. When it is a move, the mapper queues it and predicts where it should lead. The room data that comes back from the MUD confirms the move, and the marker moves.

A command counts as a move if it is:

* a direction in the session's direction list (`n`, `south`, `u`...);
* the command of an exit of the room you are in (an exit with its own command, see [Links, doors and portals](links-doors-portals.md#exits-with-their-own-commands));
* the command of a [portal](links-doors-portals.md#portals);
* a map-direction command written as `>cmd` or `>cmd>dir`.

Commands that are not moves are ignored. Scripts report the commands they send as well, so aliases that walk work like typed moves.

The status bar shows the queue as **Dir:** followed by the moves still waiting for the MUD, or `<none>`.

## How rooms are recognised

When room data arrives, the mapper takes the oldest queued move and finds the room in this order.

1. **By number.** A room whose number came from the MUD (a real vnum, from GMCP or a vnum pattern) is trusted outright. Any other number may be an old per-zone number, so it counts only when the room's name matches the one you just saw. If two rooms share a number, the mapper prefers the room it expected, then the zone with the same name, then a neighbour of the previous room, then the previous room's zone. **Use vNum to match rooms** (Map Preferences › Speedwalking) turns this on and off.
2. **By the link being followed.** The mapper looks at where the link you took leads and checks the name of that room (and the description, if description matching is on). If the name does not match, it tries another link in the same direction. If none match, it trusts the map and moves you along the link anyway.
3. **With no move queued** (you typed `look`, or you have just connected). The mapper keeps the current room if its name matches. Otherwise it relocates you only when exactly one room has the same name and description.

Rooms that have a number from the MUD get the **MUD Room Number** flag (Room Properties › Other). **Color rooms without Real vNum** (Map Preferences › Appearance › General) draws the rooms that lack one in a different colour, so you can see which rooms you still need to visit.

In **Map** mode, a move into unknown territory creates a room. See [Editing the map](editing.md#map-mode-automapping).

## Failed moves

When a move fails, the mapper must be told, or it will move the marker to a room you never reached. azMUD checks every line from the MUD against a list of failure messages. A match while moves are queued cancels the last queued move, just like a [[#NODIR]] trigger would. In Map mode that also means no room is created.

The built-in list covers common messages such as "Alas, you cannot go that way", "You can't go that direction", "There is no exit in that direction" and "The door is closed". Add your MUD's own on **Map Preferences › Configuration › Failed moves**, one regular expression per line (plain text matches literally). GMCP's `Room.WrongDir` cancels the move too.

You can also cancel by hand or from a trigger:

| Command | Does |
|---|---|
| [[#NODIR]] | Cancels the last queued move |
| `#NODIR 1` | Cancels every queued move |
| [[#OK]] | Confirms the oldest queued move now, without waiting for room data |

## The direction queue

The queue is the list of moves sent but not yet confirmed. When you move quickly, several moves can be in flight at once, and each one predicts its room from the one before.

* The button in the status bar's queue clears the queue and stops any walk.
* [[#QUEUE]] with a path recomputes the queue from the current room.
* Teleporting (**Set Current Position**, [[#TELEPORT]]) clears the queue.

## Re-finding yourself

If the marker is in the wrong room, you have several ways to put it right.

* **Set Current Position** (Actions menu, or right-click a room › **Set Current Position**) moves the marker to the room you have selected. Nothing is sent to the MUD.
* **Look (Reload Room Info)** sends the map's look command, `look` by default, and re-reads the current room. With Edit map off it only locates the room, and does not change it.
* **Find Location on MUD** sends the look command and works out where you are: by number, else by a unique name and description, else by a unique name. [[#FIND]] does the same from a script.
* The toolbar's **Refresh current room** button is the same as Look.
* **Set current location** on the toolbar moves a tracker, this session's by default, to the selected room. When sessions share a map, the status bar's **Select tracking location** chooses which one the map shows.

The look command is set in **Map Preferences › Strings and Doors › Look Command**. [[#LOOK]] reloads the current room's name, description, number and exits from the MUD, and (with Edit map on) clears its reload flags.

!!! tip
    Both **Look** and **Find Location on MUD** need the room to arrive in a form the mapper reads. If a plain `look` on your MUD does not show the exits, set **Look Command** to the command that does, or use GMCP.

## When the mapper gets lost

The usual causes, and what to do about each:

* **A failed move the mapper did not see.** Add the MUD's message to **Failed moves**. Until then, use **Set Current Position** or Find Location on MUD.
* **Rooms with the same name.** In a maze, or a forest of identical rooms, names do not tell rooms apart. Use GMCP room numbers if the MUD sends them. Mark maze rooms with **Maze** (see [Walking](walking.md#mazes)).
* **Fast walk mode.** A Fast walk ignores the MUD's output, so a locked door, a monster that blocks you or a lag spike leaves the marker ahead of you. Use Safe mode, or find your place again afterwards. Fast mode also applies to every typed move in Follow mode: the marker moves as the command is sent, without checking the room. See [Walk modes](walking.md#walk-modes).
* **Moves that change nothing visible.** A step that does not change the room, such as an unlocked door you open, is not a move. Doors with their own commands belong on a [door link](links-doors-portals.md#doors).
* **Rooms the mapper cannot recognise.** Tick **Force entry into this room** (Room Properties › Other) so a move into it is accepted without checking the MUD's output.

Extra help for a MUD with a long prompt or unusual output:

* **Automatic step confirmation** and the prompt options affect what confirms a step of a Safe or Slow walk. See [Map Preferences](preferences.md#speedwalking).
* **Record the MUD's room numbers while walking in Follow mode** fills in numbers on an old map's rooms as you walk. It is off by default, because in Follow mode the map is otherwise written only when you ask.
* **Update map on each step** controls whether the view scrolls with you during a Safe or Slow walk.

## Several sessions and one map

Sessions that share a map each have their own tracker. With **Track session window changes** (Map Preferences › Appearance › General) on, the map follows whichever session window is active.
