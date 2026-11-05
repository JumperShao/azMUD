---
summary: Returns or sets a room's free text flags, which also hold the words NoPortal, NoRecall and Maze.
syntax:
  - "%roomflags([room [, flags]])"
categories: [Rooms, Automapper]
related: ["%roomdonotenter", "%roomforceentry", "%roompause", "%roomkind", "%roomtype", "%roomint"]
---

A room has a text field for your own flags, in any format you like. `%roomflags` reads and replaces it, which makes it a
place for a script to keep notes about a room, such as `shop bank`.

## Parameters

| Parameter | Description |
|---|---|
| `room` | Optional. The room: its number, short name or name, or a `:location`. Empty means the current room. |
| `flags` | Optional. The new text. An empty string clears it. Without it, the text is only read. |

## Details

- Returns the room's flag text, or an empty string when it has none or there is no such room.
- With `flags`, replaces the whole text and returns the text you gave. To add a flag, read the old text and set the
  old text plus the new word.
- The mapper uses three words in this text itself: `NoPortal` (portal items cannot be used from the room), `NoRecall`
  (recall cannot be used from the room) and `Maze` (paths avoid the room, and a walk through it stops). The Room
  Properties window and the map's menus set them for you, and scripts can test for them, for example
  `%pos(NoPortal, %roomflags())`. Words are separated by spaces, commas or semicolons, and the case does not matter.
  Anything else in the text is yours.
- Setting the text changes the map, so Edit map has to be on.
- The room's Force Entry, Do Not Enter and Pause flags are not in this text; see [[%roomforceentry]],
  [[%roomdonotenter]] and [[%roompause]].

## Examples

```
#IF (%pos(shop, %roomflags())) {#SAY There is a shop here.}
```
Tests the current room's flag text for the word `shop`.

```
#CALL %roomflags(, %roomflags() " bank")
```
Adds the word `bank` to the current room's flags.

## Differences from cMUD

- azMUD's mapper reads and writes the words `NoPortal`, `NoRecall` and `Maze` in this text. Maps and scripts from cMUD
  that already use those words keep working.
