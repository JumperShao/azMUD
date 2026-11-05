---
summary: "Creates a trigger that fires on an MXP or XML tag."
syntax:
  - "#MXPTRIG [id] {pattern} {commands} [class [options]]"
categories: [Triggers and events, Protocols]
related: ["#TRIGGER", "#MXP", "#ACTION", "%mxp"]
---

An MXP trigger matches a tag in the MUD's MXP text rather than a line of text. It is how a script reacts to things such as
`<RoomName>...</RoomName>` that a MUD sends.

## Parameters

| Parameter | Description |
|---|---|
| `id` | Optional. A name for the trigger. |
| `pattern` | The tag's name, followed by the values of its arguments if you want to match them: `color red`. |
| `commands` | The commands to run. |
| `class` | Optional. The class to put the trigger in. |
| `options` | Optional. The usual trigger options, such as `case` or `stop`. |

## Details

- The trigger fires when the tag is closed. `%0` is the text between the opening and closing tags, and `%1`, `%2` and so on
  are captures from the pattern.
- With the options `Prompt|NoCr` the trigger fires when the tag is opened, before azMUD acts on it, and the script can change the tag's arguments. There is no `%0` then.
- The tag's arguments are in the `%mxp` record, for example `%mxp.fore`.
- Tags that MXP does not define, such as ordinary XML tags, also fire triggers.

## Examples

```
#MXPTRIG {RoomName} {#VAR roomname %0}
```
Stores the text of each `<RoomName>` element.

```
#MXPTRIG {color red} {#SHOW red text: %0}
```
Fires for text in `<color red>...</color>`.

```
#MXPTRIG {color red} {%mxp.fore=Blue} "" "Prompt|NoCr"
```
Shows red text in blue: the trigger changes the tag's `fore` argument before the colour is applied.

## Differences from cMUD

- MXP tags in [[#SHOW]]/[[#MXP]] text do not fire MXP triggers.
