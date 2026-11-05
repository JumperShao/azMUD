---
summary: Returns or sets a room's type with cMUD's encoding, where 64 means Force Entry and 128 means Do Not Enter.
syntax:
  - "%roomkind([room])"
  - "%roomkind(room, type)"
categories: [Rooms, Room types]
related: ["%roomtype", "%roomkinds", "%roomkindname", "%roomkindnum", "#ROOMKIND", "%roomforceentry", "%roomdonotenter", "%roompause"]
---

A room's type (its *kind*) groups rooms on the map: forest, city, shop, water. `%roomkind` reads and sets it the way
cMUD does, so scripts imported from cMUD or zMUD keep working. cMUD packs two room flags into the same number: add 64
for a Force Entry room and 128 for a Do Not Enter room. That leaves the numbers 1 to 63 for types.

New scripts are usually clearer with [[%roomtype]], which reads and sets the type alone and accepts type numbers of
64 and more, and with [[%roomforceentry]] and [[%roomdonotenter]] for the flags.

## Parameters

| Parameter | Description |
|---|---|
| `room` | Optional. The room: its number (a key or a vNum, see [[%roommode]]), its short name or name, or a `:location`. Empty or `-1` means the current room. |
| `type` | Optional. What to set: a type name (matched whatever its case, so `Shop` finds `shop`), or a number as described below. Without it the function only reads. |

## Details

**Reading** returns the room's type number, plus 64 when the room is Force Entry and plus 128 when it is Do Not
Enter. A room whose type is 64 or more (only [[%roomtype]] or a type name can give one) returns that type number
alone. When there is no such room, or no map is open, the result is an empty string.

**Setting** returns the value you gave. What it does depends on the value:

- A name sets the room to the map's type of that name and leaves the flags alone. A name the map does not have
  changes nothing.
- A number from 1 to 63 sets the type to that number and leaves the flags alone.
- `0` sets the type to 0 and clears both Force Entry and Do Not Enter.
- A number of 64 or more is split into flags and a type. The 64 bit turns Force Entry on, the 128 bit turns Do Not
  Enter on, and what is left is the type. `66` is type 2 with Force Entry, and `192` is type 0 with both flags. The flags are
  only ever turned on this way. To turn one off use [[%roomforceentry]] or [[%roomdonotenter]] with `0`, or set the
  room to `0` and start again.
- Setting changes the map, so Edit map must be on. With Edit map off the change is refused and the script stops with
  an error. Reading works at any time.

**Warning.** A script that sets `%roomkind` to 64 or more on a map that has a room type of that very number most
likely meant the type, not the flags. azMUD sets the flags as cMUD would, and shows a warning once for each such
number, pointing to `%roomtype`.

The Pause when speedwalking flag is not part of this number. Use [[%roompause]].

## Examples

```
#SHOW %roomkind()
```
Shows the current room's type and flags, for example `66` for type 2 with Force Entry.

```
#CALL %roomkind(, forest)
```
Sets the current room to the map's `forest` type.

```
#CALL %roomkind(1234, 128)
```
Makes room 1234 a Do Not Enter room. Its type is not changed.

```
#IF (%bitand(%roomkind(), 128)) {#SHOW This room is Do Not Enter}
```
Tests the Do Not Enter bit of the value.

## Differences from cMUD

- `%roomkind` behaves as in cMUD, with one addition: a room whose type number is 64 or more reads back as that number
  alone. cMUD could not have such a type.
- Types of 64 and more can only be set with [[%roomtype]] (or by name here). `%roomkind` cannot, because it reads 64
  and 128 as flags.
- azMUD shows the one-time warning described above.
