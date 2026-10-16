---
summary: "Runs text through your triggers as if the MUD had sent it, without showing it."
syntax:
  - "#FIRE text"
categories: [Triggers and events]
related: ["#TRIGGER", "#ACTION", "#SHOW", "#ECHO"]
---

`#FIRE` is for testing triggers and for scripts that want to reuse a trigger's work. The text is checked against your
line triggers, and each one that matches runs its script, but the text itself is not displayed.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to check against the triggers. |

## Details

- Only triggers that act on lines are tried. Triggers set to match input, prompts only, or events are skipped.
- Captures work as for real lines: `%1`, `%2` and named captures are available to the trigger's script, and `&variable`
  captures are stored.
- Changes a trigger makes to the line, such as [[#COLOR]] or [[#SUB]], are discarded, because the fired text is not shown.

## Examples

```
#TRIGGER {Hp: (%d)} {#VAR hitpoints %1}
#FIRE "Hp: 100"
```
Sets the variable `hitpoints` to 100.

## Differences from cMUD

- In cMUD, display-changing triggers act on the text currently on the screen. In aMUD they have nothing to change and
  do nothing visible.
