# Map Preferences

Map Preferences holds every option of the mapper. It looks like cMUD's mapper preferences window, with the same categories and tabs in the same order, and a few tabs of azMUD's own.

![Map Preferences on the Speedwalking tab](../images/shots/map-preferences.png){ .shot }
*Map Preferences › Speedwalking.*

## Opening it

| From | Opens at |
|---|---|
| **Options › Map Preferences…** in the main menu | Appearance |
| **Edit › Map Properties…** (++ctrl+o++) | Appearance |
| **Config › Configuration Settings…** | Configuration › Room Name |
| **⋯ › Map Preferences…** on the zone row | Appearance |
| The Mapper category in Preferences | A page with an **Open Map Preferences…** button |
| Protocols › GMCP room data in Preferences | A page with an **Open Room data…** button |

Like the main Preferences window, it has a search box, and **OK**, **Apply** and **Cancel**. Nothing is stored until you press OK or Apply. A line next to the buttons counts the changes.

## Where each option is saved

The top of every tab says where its options live.

* **In the map's `.ini`.** The file next to the `.dbm`, with the same name. It holds the options of the map, so they apply to every session that uses the map. Only the keys you change are written, and keys azMUD does not know are kept. Most of Appearance, Interface and Strings and Doors are here, and some options on Speedwalking.
* **With the session.** In the session's profile, so they apply to whichever map the session opens. All of Configuration (except the prompt waits), the walk mode, step confirmation, the Safe burst, the maze stop, and the run command are here. Scripts read and write them with `%pref`.
* **In the map database.** The grid spacing belongs to the zone, and the two door strings to the Door and Locked Door link kinds.

A tab that has options of more than one kind says so on the option's row.

A map whose `.ini` never set a colour keeps following azMUD's light or dark theme. Choosing a colour of your own keeps it. A background colour in the `.ini` makes the whole map use cMUD's colours (see Use cMUD's colours below).

## Appearance

### General

| Option | What it does |
|---|---|
| **Show untested links as gray** | Links you have never walked draw dashed |
| **Show room numbers** | Draws the room's vnum on the map |
| **Draw X in Do Not Enter rooms** | A red cross in Do Not Enter rooms |
| **Track session window changes** | When sessions share a map, the map follows the location of whichever session window is active. The status bar's **Select tracking location** chooses one by hand. |
| **Color rooms without Real vNum** | Draws rooms whose number the MUD has not given yet in one colour, so you can see which still need a visit |
| **Color of rooms without Real vNum** | The colour for those rooms |
| **Font**, **Size**, **Font style**, **Color** (Set Map Font) | The font of room names, room numbers and labels without a style of their own. The size is at 100% zoom and grows with the zoom. Style is Regular, Bold, Italic or Bold italic |
| **Show room names on the map** | azMUD's own |
| **Show the grid** | Draws the grid, in edit mode too. Also **View › Grid › Grid** |

### Colors

| Option | What it colours |
|---|---|
| **Background color** | The map's background. Empty follows the app theme. A colour of your own draws the whole map in cMUD's colours |
| **Room color** | Rooms with no colour of their own or of their room type |
| **Line color** | Links whose link kind has no colour of its own |
| **Level below color**, **Level above color** | The rooms of the neighbouring levels |
| **Selected color** | Selected rooms and links, and drag previews |
| **Solid below**, **Solid above** | Shades the level below, or above |
| **Grid color** | The grid. A zone's own grid colour wins |
| **Use cMUD's colours (a white map) instead of the app theme** | Session option. Maps with a background colour in the `.ini`, and zones with their own colour, always use cMUD's colours |

Colours are typed as `#RRGGBB`, or picked.

## Configuration

These tabs are saved with the session. For the first four, the [configuration wizard](setup.md#the-configuration-wizard) sets most of them for you.

### Room Name

| Option | What it does |
|---|---|
| **Room Name** | The MUD shows room names. Off, rooms are told apart without them |
| **Name Start Line** | The name's line in the room's paragraph. 0 is the first line |
| **Parse vNum in Name** | A regular expression on the name line. Group 1 is the room number. Empty means no number |
| **Match Room Name at End of line** | The name may follow a prompt on its line |
| **Name ends with period** | Only lines ending in a period are names |
| **Room Name uses Proper-case** | Only proper-case lines are names |
| **Room name colour** | The colour of the name, as `#RRGGBB` or a colour name (`bold yellow`). **Use the last room's colour** fills it in. Empty means any colour |
| **Room name pattern** | A regular expression. Group 1 is the name |

### Room Description

**Room Description** captures every line between the name and the exits.

### Room Exits

| Option | What it does |
|---|---|
| **Multiline Exits** | The exit list goes on over the lines after the exit line, or is one exit per line |
| **Exit in Prompt** | The exits are in the prompt after the room |
| **Exit in Room Name** | The exits are in brackets at the end of the name line |
| **Exit line keyword (a pattern)** | A regular expression for the exit line. Group 1 is the exit list. The mapper finds rooms by their exit line |
| **Exits come before the description** | For MUDs that list the exits first |

### MUD Prompt

| Option | What it does |
|---|---|
| **Auto Prompt detect** | Lines such as `text>`, `[text]` or mostly numbers are taken for prompts |
| **Prompt char** | A line starting with it is a prompt |
| **Prompt trigger pattern** | A regular expression that matches the prompt |
| **Wait for prompt in SAFE speedwalking** | A Safe walk sends the next burst on the prompt |
| **Wait for prompt in SLOW speedwalking** | A Slow walk sends the next step on the prompt |
| **Allow blank line to trigger speedwalking as prompt** | A blank line counts as the prompt for those two waits |
| **A blank line ends the room** | For the text capture, a blank line ends the room's paragraph, as a prompt does |

The three prompt-wait options are saved in the map's `.ini`.

### Room data

**Room data from** chooses the source: Automatic, GMCP, MXP room tags, Text capture or Scripts (#TAG). The GMCP block has the message and the paths for each field. See [Where room data comes from](setup.md#where-room-data-comes-from).

### Failed moves

**Messages that cancel a move** is one regular expression per line, with plain text matching literally. A match cancels the last queued move, like a [[#NODIR]] trigger, and pauses a Slow walk. See [Failed moves](following.md#failed-moves).

## Interface

| Option | What it does |
|---|---|
| **Snap to grid** | Dragged rooms, new rooms and bends snap to the zone's grid. Also **View › Grid › Snap to Grid** |
| **Output room info when offline** | Without a connection, moving on the map shows the room's name, description and exits in the session window |
| **Auto Connect** | **All directions**, **Not diagonals** or **None**: links a room made in Map mode to its neighbours on the grid |
| **Only autoconnect using keypad** | Auto Connect links only rooms made with Zone › Keyboard Creation |
| **Only autoconnect stub exits** | A move to where a room of the same name stands links to it, if its exit back is a stub or missing |
| **Hint** | The room tooltip. Use `@vars`, `%func`, `\n`, `<id>`, `<vnum>`, `<name>`, `<x>` and `<y>`. Empty uses azMUD's own tooltip (name, key, vnum, zone) |
| **Drag to select rooms** | Dragging empty space selects rooms. Off, it scrolls the map |
| **Always link to an existing room in that direction** | A move to where a room already is links to it, whatever its name |
| **Grid X spacing**, **Grid Y spacing** | The grid of the zone you are viewing, in map units. Rooms are 120 by default. Also on Zone Properties |

## Strings and Doors

See [Doors](links-doors-portals.md#doors). The options are **The door string**, **Command send to unlock and open locked door**, **Default door name if %2 is not defined**, **Only send door command, do not send direction**, **Open doors while walking** and **Look Command**.

**Look Command** is what **Actions › Look** and **Find Location on MUD** send (also [[%look]] and [[#LOOK]]). It cannot be empty. The default is `look`.

## Speedwalking

See [Walking](walking.md) for what these do.

| Option | Saved in | What it does |
|---|---|---|
| **Speedwalking Mode** | Session | Fast, Safe, Slow, or the map's default |
| **Automatic step confirmation** | Session | Match first line of room Description, Match Room Name or Disable automatic confirmation |
| **Speedwalk when double-click on room** | Map | Off, a double-click only selects |
| **Update map on each step** | Map | The map scrolls with you at each step of a Safe or Slow walk. Off, it scrolls to you when the walk ends |
| **Highlight speedwalk path** | Map | Highlights the walk in progress. [[#PATHHIGH]] highlights either way |
| **Add door commands to Saved Paths** | Map | Door commands appear in the paths [[%pathfrom]] makes |
| **Warn about long speedwalks** | Map | Asks before a walk from the map with more steps than the limit below |
| **Use vNum to match rooms** | Session | The MUD's room numbers identify the room you are in |
| **Maximum steps in Safe mode** | Session | Steps per Safe burst. 0 sends them all. Empty uses the map's setting |
| **A long speedwalk has more than** | Map | The limit for the warning, in steps |
| **Record the MUD's room numbers while walking in Follow mode** | Session | Fills in numbers on an old map's rooms as you walk. Off by default |
| **Speedwalk run command** | Session | The MUD's speedwalk command, such as `run`, used by [[#RUN]] |
| **Walks stop at a maze** | Session | **In its first room** or **Before entering it** |
| **Timeout value (1000 = 1 sec)** | Session | How long a Slow walk waits for each step |
| **Timeout aborts walk** | Session | Off, an unanswered step is confirmed and the walk goes on |

The last two are also on Preferences › Scripting › Slow walking.
