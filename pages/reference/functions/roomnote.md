---
summary: Returns or sets the notes of a room.
syntax:
  - "%roomnote([room])"
  - "%roomnote(room, text)"
categories: [Rooms]
related: ["%roomname", "%roomdesc", "%roomint", "%roomcom"]
---

Each room has a free text note for you, shown in Room Properties. `%roomnote` reads or replaces it.

## Parameters

| Parameter | Description |
|---|---|
| `room` | Optional. The room: its number (a key or a vNum, see [[%roommode]]), its short name or name, or a `:location`. Empty or `-1` means the current room. |
| `text` | Optional. The new note. An empty string clears it. Without it the function only reads. |

## Details

- Reading returns the note, an empty string when the room has none, or an empty string when there is no such room.
- Setting replaces the whole note and returns the text you gave. To add to a note, read it first.
- Setting changes the map, so Edit map must be on. Reading works at any time.

## Examples

```
#SHOW %roomnote()
```
Shows the note of the current room.

```
#CALL %roomnote(, %concat(%roomnote(), "|Locked at night"))
```
Adds a line to the note.

## Differences from cMUD

- None.
