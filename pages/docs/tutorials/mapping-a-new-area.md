# Mapping a new area

The mapper draws a map as you explore. You switch it to Map mode, walk around, and every room you enter is added and linked to the one before. In this tutorial you start a new map, explore, fix a mistake, and then set the mapper up for a MUD that does not send GMCP room data, using the configuration wizard.

**You will build:** a new map of a few rooms, corrected by hand, and a mapper configuration that reads rooms from plain text.

## What you need

- azMUD open on a connected session with the map docked beside the output (**Tools › AutoMapper** shows or hides it).
- The steps use [Loopback Town](index.md#the-practice-world). A new map **replaces the session's map**: Loopback Town gives you its own map again each time you start it with `--loopback`, so nothing is lost. On your own MUD, a session without a map starts with this very step.
- [Speedwalking](speedwalking.md) is useful but not required.

## Steps

### Start a map

1. Choose **Tools › Map › New Map…**. azMUD makes an empty map, `map.dbm`, in the session's folder and opens it. The map pane shows nothing yet.

2. Choose Map mode. In the map's toolbar click the button whose tooltip reads **Mapper map mode**, or use the map's **File › Map**. In Map mode the map is unlocked for editing, and the toolbar's **Edit map** button lights up. (In Follow mode the mapper only shows where you are, and cannot change the map.)

    The first time a session goes into Map mode, the mapper configuration wizard opens. Loopback Town sends GMCP room data, which needs no configuration, so click **Cancel**. You use the wizard later in this tutorial.

3. Make the first room. Type `look`. The room you are standing in, the Town Square, appears in the middle of the map and is marked as your position.

    ![A new map with its first room](../images/shots/tut-map-first-room.png){ .shot }
    *The map pane after a New Map, in Map mode, with the Draw toolbar showing and one room, the Town Square, with the player marker on it.*

    If no room appears, click the toolbar button **Refresh current room** (it reads the room again).

### Explore

4. Walk. Type `n`, `n`, `s`, `s`, `e`, `e`. Each step adds a room beside the one before it, in the direction you moved, and links the two. After the six steps the map holds the Town Square, the North Road, the Temple of the Dawn, Market Street and the Spice Market.

    The mapper takes the name, the exits and the room number from the MUD, and does not need you to name or number anything.

5. Walk into a room you have already mapped. Type `w`, `w`. The first step takes you to Market Street, the second to the Town Square. Neither adds a room: the mapper recognises the room by its number and moves your marker.

### Fix a mistake

Everything on the map can be changed by hand while **Edit map** is on. Suppose the Temple is drawn crooked.

6. In the toolbar make sure **Edit map** is on (it is, in Map mode). The Draw toolbar appears with the Select, Room and Text tools, undo, redo and delete.

7. Click the Temple of the Dawn to select it, and drag it to a new place. It snaps to the grid as you drop it. To link two rooms, drag one of a room's unexplored exit stubs onto another room, or hold ++alt++ and drag from a room's edge. Right-click a room or a link for the menu of what you can do to it: for a room, **Edit › Colour** and **Edit › Kind** among others; for a link, **Delete link**, **One way** and **Door**.

    ![Fixing the map in Edit mode](../images/shots/tut-map-edit-fix.png){ .shot }
    *The map with Edit map on: the Draw toolbar, the Temple of the Dawn selected, and its right-click menu open.*

8. Undo whatever you like with ++ctrl+z++ (++cmd+z++ on a Mac) while the map has focus, or the Draw toolbar's undo button. Every change you make, a whole drag included, is one undo step.

9. Double-click a room (with Edit map on) to open its **Room Properties**, where you can change its name, notes, type, cost and flags. **Edit › Room Properties…** (++ctrl+p++) opens the same window for the selected room.

### Stop mapping

10. When the area is done, switch back to Follow mode, or click **Edit map** off. With Edit map off nothing can change the map, by you, by scripts or by automapping. This is deliberate: you cannot damage a finished map by wandering around.

11. Choose **Tools › Map › Save Map** (⌥⌘S). azMUD also saves every minute and when you disconnect, so this only makes certain.

## Set up the mapper for a MUD without GMCP

MUDs that send GMCP room data (Aardwolf and the IRE MUDs do) need no setup: the mapper reads the room's name, exits and number from it. Other MUDs show the room as text, and the mapper has to learn what that text looks like: which line is the name, which lines are the description, and which line lists the exits. The configuration wizard learns it from one example.

12. Switch the mapper to Follow mode (the toolbar button **Mapper follow mode**), stand in the Town Square, and open the map's menu **Config › New Configuration…**. The wizard opens on step 1 of 3, **Room text**. (Follow mode matters: the wizard sends one move to the MUD, and only in Follow mode does the mapper move your marker with it.)

13. Next to **Room data from**, choose **Text**. (Auto means GMCP when the MUD sends it, then MXP tags, then text.) Loopback Town sends GMCP, so choosing Text is what makes it behave like a plain MUD for this exercise.

14. In **Move command**, type a command that leads out of the room you are in, to a room that is on the map. Type `north`. Click **Send and Capture**. The wizard sends it once, and the text the MUD sends back, up to the prompt, fills the box below: the North Road.

    ![The configuration wizard, room text step](../images/shots/tut-wizard-text.png){ .shot }
    *Step 1 of the wizard: Room data from set to Text, the move command north, and the North Road room text captured in the box.*

15. Click **Next ›**. Step 2 of 3, **Mark the room**, shows the lines in their colours with the wizard's guess highlighted: the name, the description, the exit line and the prompt. In the example, the room name `North Road` is in bold yellow, the line `[Exits: south north east]` shows the exits and the last line is the prompt.

16. Correct the guess if it is wrong: select a line and click **Room Name**, **Description**, **Exits**, **Prompt** or **Not Part of the Room**. The mapper needs the exit line above all.

    ![Marking the room](../images/shots/tut-wizard-mark.png){ .shot }
    *Step 2: the captured lines with the name line, the description, the exit line and the prompt highlighted, and the buttons Room Name, Description, Exits, Prompt and Not Part of the Room above them.*

17. Click **Next ›**. Step 3 of 3, **Settings**, lists the settings the wizard derived, before and after, and runs a test over your text: it says what it found as the name and the exits. Click **Finish** to keep them, or **Cancel** to change nothing.

    Some MUDs have their own run command (Aardwolf's is `run`). The same step lets you enter it, so that `#RUN` and map walks send `run 3en` instead of one command per step.

18. You are in the North Road now. Type `s` to go back to the Town Square, switch to Map mode again, and type `s`, `s`. The South Road and the South Gate are added to the map, found from the room text and not from GMCP.

If the wizard guesses wrong on a MUD with unusual room text, mark the lines yourself in step 2, or run **Config › Reconfigure…** later when you meet a room that fails. The settings are kept for this session, and **Config › Configuration Settings…** opens them in Map Preferences.

## Check it works

- After the walk in step 4 the map shows five linked rooms, and your marker is on the Spice Market.
- Walking back into a room you have already mapped (step 5) does not add a second one.
- With Edit map off, dragging a room does nothing.
- After **Finish** in the wizard, Map Preferences › Configuration shows the capture settings you marked.

## What next

- [Room types from GMCP](room-types-from-gmcp.md): colour the rooms you have mapped by terrain.
- [Portals and mazes](portals-and-mazes.md): flags for rooms where recall does not work.
- The [mapper](../mapper/index.md) section describes zones, labels, links and doors.
