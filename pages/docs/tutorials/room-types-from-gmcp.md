# Room types from GMCP

A room type gives rooms of one kind a colour on the map: forest rooms green, water rooms blue, shops gold. Many MUDs tell the client each room's terrain in their GMCP room data. In this tutorial you make the map set each room's type from that terrain as you walk, creating a type the first time the MUD names a terrain the map does not know.

**You will build:** a GMCP trigger that sets the current room's type from `terrain`, a room type with a colour, and a map that fills in as you explore.

## What you need

- azMUD open on a connected session with its map open. The steps use [Loopback Town](index.md#the-practice-world), whose GMCP room data names the terrain `city` for every room; on a real MUD such as Aardwolf the terrain changes from room to room, and so do the colours.
- **Edit map** switched on. Changing a room's type changes the map, and every change to the map needs it. (Map mode switches it on by itself.)
- [Mapping a new area](mapping-a-new-area.md) first, if you have not used the map before.

## Steps

### Make a room type by hand

1. Click the toolbar's **Edit map** button on the map, so it is lit. This is the master switch for changes to the map. If the mapper configuration wizard opens (it does once per session, the first time), click **Cancel**: Loopback Town needs no configuration.

2. Choose **Edit › Room Types…** in the map's menu. The dialog lists the map's room types. Click **Add Type** and fill in the boxes:

    - **Number**: leave the number azMUD suggests (the next free one). The number is what scripts use, and a room's type is stored as it.
    - **Name**: `city`. GMCP names terrain, so this name must be the terrain exactly, though case does not matter.
    - **Room color**: `#5B8DB8`, a colour name, or a number.

    ![The Room Types dialog](../images/shots/tut-room-types-dialog.png){ .shot }
    *Edit › Room Types… with a type named city selected, its Number, Name and Room color filled in, and the list of existing types on the left.*

3. Click **OK**. You can do the same from the command line, which is handy in scripts:

    ```
    #ROOMKIND city #5B8DB8
    ```

    [[#ROOMKIND]] adds a type (or changes the colour of the one with that name). With nothing after it, it lists the map's types.

### Set a room's type from a script

4. Give a room a type by hand to see the colour. With Edit map on, type:

    ```
    #CALL %roomtype(, city)
    ```

    [[%roomtype]] sets the type of a room, by name or number; the empty first argument means the room you are standing in. [[#CALL]] runs a function and throws its result away. The room you stand in is now filled with the city colour. Type `#SHOW %roomtype()` to read it back: the number of the type.

    `%roomtype` sets the type and nothing else, whatever its number. cMUD's [[%roomkind]] reads a number of 64 or more as the room flags Force Entry (+64) and Do Not Enter (+128), so it can set only types 1 to 63 by number. That is why azMUD has the separate function.

### Do it for every room, from GMCP

5. Make a GMCP trigger. Type it on one line:

    ```
    #TRIGGER {^room\.info$} {#IF (%maplocked() = 0 and %gmcp.room.info.terrain != "") {#IF (%roomkindnum(%gmcp.room.info.terrain) < 0) {#ROOMKIND %gmcp.room.info.terrain};#CALL %roomtype(, %gmcp.room.info.terrain)}} "" {gmcp|regex}
    ```

    The option `{gmcp|regex}` makes the pattern match the name of a GMCP message, here `Room.Info`, which arrives every time you enter a room or look. Without the `prompt` option the trigger runs after the mapper has handled the message, so the current room is already the room the message describes. In order, the script checks that the map is unlocked ([[%maplocked]] is 0 while Edit map is on), and that the message has a terrain, creates a type named like the terrain when the map has none ([[%roomkindnum]] answers -1 for an unknown name), and sets the current room's type.

6. Walk around. Type `look` and then walk: `e`, `e`, `w`, `w`. Every room you enter becomes a `city` room, and the rooms fill with the colour as you pass.

    ![The map coloured by room type](../images/shots/tut-room-types-map.png){ .shot }
    *The map after walking the town: the rooms visited filled in the colour of the city type, the other rooms the map's default.*

7. See the types the trigger created. Choose **Edit › Room Types…** again, or type [[#ROOMKIND]] on its own, which lists them as `number: name`. In Loopback Town there is only `city`. On a MUD with many terrains you will find a type for each one you have walked through. Open the dialog to change a type's colour, name or description: renumbering a type moves its rooms with it.

### A cMUD package's way

Some cMUD packages that colour rooms by terrain define an event of their own, often called `onRoomInfo`, and raise it from a GMCP trigger with [[#RAISEEVENT]]. azMUD has no built-in event of that name; the package's own trigger raises it. Its script has the same shape as above, with named parameters for the room and the GMCP data, for example:

```
#CALL %roomtype($RoomKey, $RoomInfo.terrain)
```

You can import such a package (see [Packages](packages.md)), and it works with the functions shown here. Writing it as one GMCP trigger, as in step 5, needs no event.

## Check it works

- **Edit › Room Types…** lists a type called `city` with your colour.
- The rooms you walk through are filled with that colour. Rooms you have not visited since you made the trigger are not.
- With **Edit map** off, walking changes nothing and no error appears. The `%maplocked() = 0` test does this.

If nothing is coloured, type `#SHOW %gmcp.room.info.terrain`: it should show the terrain. If it shows nothing, your MUD names the field differently (IRE calls it `environment`); change the name in the trigger. The GMCP tab of **Tools › Script Debugger** shows exactly what your MUD sends.

## The finished script

```
#ROOMKIND city #5B8DB8
#TRIGGER {^room\.info$} {#IF (%maplocked() = 0 and %gmcp.room.info.terrain != "") {#IF (%roomkindnum(%gmcp.room.info.terrain) < 0) {#ROOMKIND %gmcp.room.info.terrain};#CALL %roomtype(, %gmcp.room.info.terrain)}} "" {gmcp|regex}
```

## What next

- [Portals and mazes](portals-and-mazes.md): more room flags that change how paths are found.
- [[#UNROOMKIND]] removes a type, and [[%roomkinds]] lists the types as a database variable.
- The [mapper](../mapper/index.md) section describes room types and colours.
