# Room types

A room type, called a room kind in cMUD, labels a room as a shop, a forest, a road, an inside room and so on. Its main use is colour: rooms of a type are filled with the type's colour, so you can read the map at a glance. Scripts can read and set a room's type too.

![Edit, Room Types: a list of types with numbers, names and colours](../images/shots/room-types.png){ .shot }
*Edit › Room Types.*

Types belong to the map, and are stored in it (in cMUD's `KindTbl`). A map you import keeps its types. Type 0 is the default for rooms with none and cannot be removed.

## Editing the types

Choose **Edit › Room Types…**. It needs Edit map on, and works like this:

* The list on the left has the types. Select one to edit it.
* **Number** is what [[%roomtype]] and [[%roomkind]] use. Numbers must be 1 or more (0 is the default type), and each is used once. Types 1 to 63 are the ones cMUD's [[%roomkind]] can set by number.
* **Name** is what you see in menus and in scripts. Two types cannot share a name.
* **Description** is a note for yourself.
* **Room color** fills rooms of this type. Type `#RRGGBB`, a colour name or a number. Empty uses the map's room colour.
* **Add Type** adds a type with the next free number.
* **Remove** removes the selected type. Its rooms become type 0.

Press **OK** to apply every change at once, as one undo step, or **Cancel** to drop them.

**Renumbering moves the rooms with the type.** If you change a type's number, every room of that type follows to the new number. Two types can swap numbers. This matters if a script maps something such as GMCP terrain to a type by its position in a list: the script needs the order of the list.

## Giving rooms a type

* **Room Properties › Appearance › Room type** sets one room's type.
* In the map, right-click a room (or a selection) and choose **Edit › Kind**. It applies to every selected room when the room you right-click is in the selection.
* **Edit › Colour** in the same menu, and **Fill colour** in Room Properties, give rooms a colour of their own, which wins over the type's.

A room is filled with its own colour if it has one, else its type's colour, else the map's room colour (**Room color** in Map Preferences › Appearance › Colors).

## Setting types from scripts

[[%roomtype]] reads or sets a room's type, by number or by name. With no room it means the current room. Any number the map has a type for works, 64 and more included. It refuses a type the map does not have, with a warning, and returns -1. Setting a type needs Edit map.

```
#CALL %roomtype(, shop)
#SHOW %roomtype()
#SHOW %roomkindname(%roomtype())
```

**GMCP terrain.** Many MUDs send a terrain with each room. azMUD reads it but does not turn it into a room type by itself, so you can decide what each terrain maps to. Make a type for each terrain once, with the same names as the MUD uses:

```
#ROOMKIND forest green
#ROOMKIND city grey
#ROOMKIND inside brown
```

Then a script that runs when you enter a room sets the type from the terrain. In Map mode (or with Edit map on), this event script does it:

```
#CALL %roomtype(, %gmcp.room.info.terrain)
```

Names are matched with the map's types regardless of case. A terrain the map has no type for is refused with a warning, so add it with [[#ROOMKIND]] and run the script again.

### The commands and functions

| Name | Does |
|---|---|
| [[#ROOMKIND]] `name [color] [number]` | Adds a type, or changes the one of that name. With no arguments it lists the types. |
| [[#UNROOMKIND]] `type` | Removes a type. Its rooms become type 0. |
| [[%roomkinds]] | The map's types as a database variable, `number=name` |
| [[%roomkindname]] `(type[, name])` | A type's name, or rename it |
| [[%roomkindnum]] `(type[, number])` | A type's number, or renumber it (its rooms follow) |
| [[%roomkindcolor]] `(type[, color])` | A type's colour |
| [[%roomkinddesc]] `(type[, text])` | A type's description |
| [[%roomtype]] `(room[, type])` | A room's type alone |

Reading these needs no Edit map. Changing them does.

## Why %roomkind only sets types 1 to 63

[[%roomkind]] is cMUD's function, and azMUD keeps it as cMUD has it. In cMUD it carries more than the room's type:

* a number under 64 is the type;
* 64 added means **Force Entry**, and 128 added means **Do Not Enter**.

So `%roomkind(,66)` in cMUD means type 2 plus Force Entry, even if you meant your type 66, `inside`. azMUD does the same, so that your imported scripts behave as they did. A number of 64 or more sets the type to what is left under 64 and turns on the flags its 64 and 128 stand for. It does not turn a flag off: `%roomkind(,0)` clears both. A name, such as `%roomkind(,inside)`, sets the type of that name, whatever its number.

When a map has a room type numbered 64 or more, use [[%roomtype]] to set it. It sets only the type, and reads back as that number. The flags have functions of their own:

| Function | Flag |
|---|---|
| [[%roomforceentry]] `(room[, 0\|1])` | Force Entry |
| [[%roompause]] `(room[, 0\|1])` | Pause when speedwalking |
| [[%roomdonotenter]] `(room[, 0\|1])` | Do Not Enter |

A script that passes [[%roomkind]] a number of 64 or more on a map that has a type of that very number gets a warning, once, pointing to [[%roomtype]].

In Lua, `azmud.map.getprop(id, "type")` is the type alone, and `"kind"` is cMUD's `%roomkind` with its bits. See [Scripting the mapper](scripting.md#lua).
