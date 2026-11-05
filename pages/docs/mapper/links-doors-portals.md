# Links, doors and portals

A **link** joins two rooms through an exit. Most are plain moves such as `n` or `east`. Some need a command first, such as opening a door, and some are not moves at all, such as a recall or a portal that carries you across the map. This page covers all of them.

## Link kinds

Every link has a **kind**. The map starts with three: Normal Exit, Door and Locked Door. A kind decides how its links look and what the walker sends before it crosses a door.

Open **Edit › Link Kinds…** to see and change the map's kinds. It needs Edit map on.

![Edit, Link Kinds: the list of kinds and the settings of the selected one](../images/shots/link-kinds.png){ .shot }
*Edit › Link Kinds, with the Door kind selected.*

Select a kind in the list, which shows how many links use it, and edit it on the right:

| Field | What it does |
|---|---|
| **Name** and **Description** | Your labels for the kind |
| **A door** and **Locked** | Whether links of this kind are doors, and locked ones |
| **Door script** | Sent before a walk crosses a door of this kind. `%1` is the direction, `%2` the door's name |
| **Line style**, **Line color** | How links of this kind are drawn. Empty colour uses the map's line colour |
| **Inner line** | A second, thinner line inside the first: its width and colour |
| **Door fill**, **Door border** | The door marker's colours |

Colours are `#RRGGBB`, a colour name or a number. The line style and inner line follow cMUD's column names, and how cMUD draws them is inferred.

**Add Kind** makes a new kind. **Remove** deletes the selected one, and its links become Normal Exit links. Press **OK** to apply all your changes as one undo step.

Set a link's kind on its Exits page in [Room Properties](room-properties.md#exits), where **Kind** lists the map's kinds.

## Doors

A door is a link that needs a command before you walk through it.

* In the link's menu, **Door** ticks the link as a door. **Edit › No Door / Door / Locked Door** sets its state, and **Door Name…** gives it a name. In Room Properties › Exits there is a **Door** box with a name beside it.
* Doors draw as markers on the link, in the **Door fill** and **Door border** colours of the link's kind, so a locked door can look different from an open one.
* From a script, [[#DOOR]] `direction [name]` puts a door in a direction from the current room, and [[%doorname]] reads a door's name. "The door is closed" is in the built-in list of [failed moves](following.md#failed-moves), so the move you tried is cancelled without a trigger of your own.

When a [walk](walking.md) crosses a door, azMUD first sends the door script of the link's kind. The default scripts are `open %1` for a door and `unlock %1;open %1` for a locked door. `%1` becomes the direction's long name ("open north"), and `%2` is the door's name, or the map's default door name when the link has none.

You set the two door strings, and a few related options, on **Map Preferences › Strings and Doors**:

| Option | What it does |
|---|---|
| **The door string** | The Door kind's script (`open %1`) |
| **Command send to unlock and open locked door** | The Locked Door kind's script |
| **Default door name if %2 is not defined** | `%2` for a door with no name. Empty means `door`. |
| **Only send door command, do not send direction** | The door command takes the place of the move, for door scripts that move you (`open %1;%1`) |
| **Open doors while walking** | A walk sends the door command before it goes through. Off, the walk sends the move alone. |

The two door strings are saved in the map, since they are the scripts of the Door and Locked Door kinds. The others are saved in the map's `.ini`. **Add door commands to Saved Paths** (Speedwalking) puts the door commands in the speedwalk paths the map makes with [[%pathfrom]].

## Portals

A portal is a command that takes you from wherever you are to a fixed room: `recall`, `home`, `cast recall`, `port moonwell`. The path finder treats a portal as a link from every room to the portal's destination.

Open **Edit › Portals…** to see the map's portals. It needs Edit map on. Changes apply together when you press **OK**, as one undo step.

![Edit, Portals: a list of portals with command, destination, cost, type and enabled](../images/shots/portals.png){ .shot }
*Edit › Portals.*

| Column | Meaning |
|---|---|
| **Command** | The exact command that teleports you. Rename a portal by editing it. |
| **Leads to** | The destination room |
| **Cost** | What using the portal costs the path finder, at least 1 |
| **Type** | **Portal** or **Recall** (below) |
| **Enabled** | Off, paths do not use the portal |

**Add Portal** adds a portal to the selected room, or to the current room if none is selected. **Remove** deletes the selected portal.

### Cost

A path uses a portal when it is the cheapest way. A free teleport such as `home` should cost 1. A portal that costs you something should cost more: on Aardwolf, `recall` costs half your moves, so a cost of 30 to 50 keeps it for long trips, and the walker takes the stairs for a short one. See [Costs](walking.md#costs-and-do-not-enter).

### Portal or Recall

The two types differ in where they are blocked:

* A **Portal** is a portal item or spell (`port <key>`). It is not used from a **No Portal** room.
* A **Recall** is `recall` or `home`. It is not used from a **No Recall** room.

A new portal whose command is `recall` or `home` starts as a Recall, and any other as a Portal. Maps cMUD saved have no type, and azMUD reads them the same way, by command. Set **No Portal** and **No Recall** on a room in [Room Properties](room-properties.md#other) or its right-click menu under **Edit**.

When a room blocks a portal the path needs, the path may walk to a room that allows it first, if that is the cheapest way.

### Portals from scripts

| Command | Does |
|---|---|
| [[#PORTAL]] `name [room]` | Creates a portal, or moves an existing one to a room. With no room, the current one. |
| [[#UNPORTAL]] `name` | Removes the portal |
| [[%portal]] `(name[, room])` | The portal's destination, or set it |
| [[%portalenabled]] `(name[, value])` | Whether a portal is enabled, and turn it on or off |
| [[%portalenable]] | The same as `%portalenabled` |

[[#PORTAL]], [[#UNPORTAL]] and switching a portal on and off with [[%portalenabled]] or [[%portalenable]] are the one kind of map change a script may make with **Edit map off**. An alias that turns a portal on and off as you play, such as one for the days a spell is on cooldown, works in Follow mode:

```
#ALIAS noport {#CALL %portalenabled("cast recall", 0)}
#ALIAS allport {#CALL %portalenabled("cast recall", 1)}
```

**Recall** on the Actions menu moves the marker to the recall location without sending anything. Your recall command is a portal, or your own alias.

## Exits with their own commands

Not every exit is a compass direction. A link can carry its own command, such as `enter portal`, `climb tree`, `sleep bed;wake` or `swim`.

* On the Exits page of Room Properties, the **Name** box (the command that crosses the link) holds it. It is sent in place of a direction. Several commands may be joined with `;`.
* When you type that command, the mapper recognises it as a move through the link, since commands of the room's exits count as moves. See [How a move is tracked](following.md#how-a-move-is-tracked).
* A walk sends the command as it is, between the runs of directions. It appears in speedwalk strings in parentheses: `.3n2e(enter portal)w`.
* Exits with their own commands are drawn with a solid dot at the lower right of the room. Up and down exits draw as triangles.
* From a script, [[%roomportal]] `(room, name, destination)` makes a one-way exit with the given command, and [[%roomlink]] and [[%roomexit]] read and set links by direction.

## Other exit markings

* **One-way** links have an arrowhead.
* **Unexplored** exits are stubs that end in the open. Dragging one onto a room links it. See [Editing the map](editing.md#linking-rooms).
* **Links between zones** and across levels are stubs, and a zone link shows the other zone's name.
* **Untested** links, ones you have not walked yet, draw dashed when **Show untested links as gray** is on.
