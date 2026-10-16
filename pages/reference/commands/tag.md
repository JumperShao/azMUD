---
summary: "Tells the mapper what kind of line has just arrived: a room name, a description, exits, a room number or a prompt."
syntax:
  - "#TAG kind [value ...]"
categories: [Automapper]
related: ["#NOMAP", "#CONFIGURE", "#LOOK", "#TRIGGER"]
---

The mapper normally finds rooms by itself. When a MUD's room layout cannot be recognised, you can write triggers that
tag the lines instead: one trigger on the room name line, one on the exits line, one on the prompt. `#TAG` is the command
those triggers run.

## Parameters

| Parameter | Description |
|---|---|
| `kind` | One or more of `name`, `desc`, `exit`, `vnum`, `flags`, `prompt`, `descpara` (the whole paragraph is the description) and `exitpara` (the whole paragraph is exit information). Join several with commas and no spaces. |
| `value` | Optional, one per kind in the same order. What the line contributes. Without a value, the whole line is used. |

## Details

- A value is taken literally; it is not expanded, except that a value that is a single variable or function (`@RoomName`,
  `%1`) gives that variable's or function's value.
- A `prompt` tag ends the room: the mapper then processes what has been tagged since the last prompt.
- After you have created tag triggers, reconfigure the mapper so it uses them (see [the mapper guide](../../mapper/index.md)).

## Examples

```
#TRIGGER {^~[(*)~]$} {#TAG name %1}
```
Treats a line such as `[Temple Square]` as the room name.

```
#TRIGGER {^~>} {#TAG prompt}
```
Treats a line that starts with `>` as the prompt.

```
#TRIGGER {(*) ~[(*)~] ~#(%d)} {#TAG name,exit,vnum {%1} {%2} {%3}}
```
One line carries the name, the exits and the room number.
