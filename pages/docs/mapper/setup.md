# Setting up the mapper

To follow you, the mapper needs two things: a map file for the session, and a way to read the rooms the MUD sends. Many MUDs send rooms in a form azMUD reads on its own. For the rest you tell the mapper where the room name, description and exits are.

## Where room data comes from

The mapper learns about the room you are in from one of four sources. **Map Preferences › Configuration › Room data** picks which one, with the setting **Room data from**:

| Setting | What the mapper reads |
|---|---|
| **Automatic** (the default) | GMCP `Room.Info` if the MUD sends it, else MXP room tags, else the text capture |
| **GMCP** | Only GMCP `Room.Info` |
| **MXP room tags** | Only the MXP room tags |
| **Text capture** | Only the room text on screen |
| **Scripts (#TAG)** | Only what your triggers tell it with [[#TAG]] |

With Automatic, once a connection has sent GMCP room data, MXP tags and text are ignored. Once it has sent MXP room tags, text is ignored.

**GMCP.** `Room.Info` gives the room's number, name, zone, terrain, description and exits, which is the most reliable source. If your MUD names the fields differently, the same page has a field for each path (**Room number**, **Name**, **Zone**, **Terrain**, **Description**, **Exits**, **Flags**, **X coordinate**, **Y coordinate**) and the message itself (**Message with the room data**). Several paths for one field are separated by `|` and tried in order. **Highest room number** drops numbers above it, for MUDs that use huge numbers for rooms that cannot be mapped. A negative room number (Aardwolf sends -1) is never used as a vnum.

**MXP room tags.** The mapper reads the room name, description, exits and number tags and completes the room on the prompt, or when the next room name starts.

**Text capture.** For plain-text MUDs the mapper reads each line with its colours, groups the lines into paragraphs that end at a prompt or a blank line, and takes a paragraph with an exit line as a room. How it finds the name, description, exits and prompt is what the wizard and the **Configuration** tabs set. See [The configuration wizard](#the-configuration-wizard).

**Scripts.** A trigger that matches a line of room text can tell the mapper what the line is:

```
#TRIGGER {^~[(*)~]$} {#TAG name %1}
#TRIGGER {^Exits: (*)} {#TAG exit %1}
#TRIGGER {^~<} {#TAG prompt}
```

The room goes to the mapper on the prompt tag, when a new name tag arrives, or on the next move. Use [[#NOMAP]] on a line the text capture should skip.

## The configuration wizard

The wizard works out the text-capture settings for a MUD that sends no GMCP or MXP room data. Run it from **Config › New Configuration…**, or **Config › Reconfigure…** to start from your current settings. It also opens by itself, once per session, the first time you switch to Map mode or turn on Edit map, unless the session already has mapper settings of its own. **Cancel** keeps your settings as they are.

![The mapper configuration wizard with the room name marked](../images/shots/mapper-wizard.png){ .shot }
*The wizard has proposed the name, description, exits and prompt. Select a line to mark it differently.*

It has three steps. **Room data from** at the top of the first step chooses where the mapper reads rooms from, as on Map Preferences; the text steps apply to Automatic and Text.

1. **Room text.** Stand in a room, type a move that takes you out of it, and press **Send and Capture**. azMUD sends that move once (without alias expansion) and records what the MUD shows up to the prompt, waiting up to five seconds by default. In Map mode no room is made from this move. Offline you can paste the MUD's text into the box, or use **Load Log File…** to read the last 300 lines of a log. The text is editable.
2. **Mark the room.** The lines appear in their colours. The wizard highlights what it thinks is the **Room Name**, **Description**, **Exits** and **Prompt**. Select a line and press a button to mark it as something else, **Not Part of the Room**, or **Propose Again**. The mapper needs the exit line.
3. **Settings.** The wizard shows the settings it derives (the name colour or line, the vnum pattern, the exit pattern, the prompt pattern, whether exits come first) before and after, and runs the capture over your text to check it finds the room you marked. This step also has **MUD run command (optional)**, for MUDs with their own speedwalk command. See [Walking](walking.md#the-muds-run-command).

**Finish** stores the settings with the session. They are not saved in the map, so they apply to every map you open in that session.

The same settings are on **Map Preferences › Configuration**: **Room Name**, **Room Description**, **Room Exits**, **MUD Prompt**, **Room data** and **Failed moves**. **Config › Configuration Settings…** opens it at Room Name. See [Map Preferences](preferences.md) for each option.

Other Config items:

* **Export Config › To txt File…** or **To Clipboard** writes the session's mapper settings as text, and **Import Config › From txt File…** or **From Clipboard** reads it back. The text is azMUD's own format: an INI `[Mapper]` section.
* **Import Config › From zfg File…** reads a cMUD mapper configuration. cMUD's binary `.zfg` is only partly understood: azMUD imports its prompt pattern, and tells you if the file is blank or in a layout it does not know.
* **Save Config** saves the session's profile, where the configuration lives.

## Opening, creating and importing maps

A session has one map file. The File menu in the map panel (and **Tools › Map**) has:

* **New** makes an empty map called `map.dbm` in the session's folder (then `map (2).dbm` and so on) without asking for a name.
* **Open…** opens the file you choose where it is. Several sessions can open the same file on purpose.
* **Save As…** saves the map, copies it with its `.ini` file, and switches this session to the copy. Other sessions sharing the old file keep it.
* **Import Map…** (under **Tools › Map**) asks how to import. **Copy into Session**, the default, copies the map and its `.ini` into the session folder and opens the copy, so the original file is never written. **Use Original File** opens it in place.

With no session, a map opens on its own for viewing and editing.

The map saves when you disconnect, when the last session using it closes, and every minute while it has changes. **Tools › Map › Save Map** saves it on demand. While a map is open, a `.azmud-lock` file sits next to it. If another running azMUD already holds the map, yours opens read-only with a warning in the status bar, so two copies never overwrite each other.

### Maps from cMUD and zMUD

azMUD uses cMUD 3's `.dbm` as its own format, so an imported map keeps its rooms, links, zones, room types, link kinds, portals, labels, notes and room scripts. The map's `.ini` file, which holds colours, the grid and the door options, is read and written too. azMUD writes back only the keys you change and keeps the ones it does not know.

Importing a whole cMUD session folder copies its map the same way. See [the guides](../guides/index.md) for importing sessions.

Old maps sometimes have room numbers that are only unique within a zone. azMUD trusts a room's number outright only when the number came from the MUD. See [How rooms are recognised](following.md#how-rooms-are-recognised).

### Where you start

Each session remembers its last room in its own profile, not in the map. When the map opens, the character is put back there before any room data arrives, so a MUD that sends no GMCP or MXP still shows you where you were. When GMCP or MXP room data arrives it corrects that.

azMUD does not send MUD-specific requests such as Aardwolf's `request room` for you. If your MUD needs one after you log in, use a GMCP trigger of your own. A connect event is too early, as GMCP is not negotiated yet and you are not logged in.

**Actions › Set Start Location** and **Set Recall Location** record the selected room (or the current one) in the map. **Recall** moves the marker there, as [[#RECALL]] does. Nothing is sent to the MUD: your recall command is your own alias or [portal](links-doors-portals.md#portals).

## Checking that it works

1. Set the mode to **Follow** and move one room. The marker should move.
2. If it does not, open **Actions › Look (Reload Room Info)** or **Find Location on MUD**. They send the map's look command and re-read the room.
3. If the marker still does not move, see [When the mapper gets lost](following.md#when-the-mapper-gets-lost).
