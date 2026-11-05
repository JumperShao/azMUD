---
summary: "Shows a list to choose from, then runs the commands you picked."
syntax:
  - "#PICK item [item...]"
  - "#PICK {list}"
categories: [User interface]
related: ["#YESNO", "#PROMPT", "#ALIAS"]
---

`#PICK` opens a pick list. You select one or more entries and press OK, and azMUD runs each selected entry as a command, in
list order. Escape runs nothing. The script waits for your answer.

## Parameters

| Parameter | Description |
|---|---|
| `item` | One entry per argument. The entry is what is shown and also the command that runs. |
| `p:text` | An entry that sets the heading of the dialog. |
| `o:1` | An entry that allows only one selection. |
| `*item` | A star in front of an entry selects it when the dialog opens. |
| `caption:command` | Shows `caption` and runs `command`. |

## Details

- A single argument that holds a list (`#PICK {@Actions}`) is split at `|` into entries. Variables in the entries are
  expanded when the dialog opens.
- Needs a window to show the dialog. Without one a warning is shown and nothing happens.
- Closing the dialog while the script waits does not run anything.

## Examples

```
#PICK {get all corpse} {get all.coins corpse} {sac corpse}
```
Choose any of the three commands, and they run in order.

```
#VAR Actions "p:Select an action|o:1|kill @mob|kick @mob|*stun @mob"
#PICK {@Actions}
```
A list kept in a variable, with a heading, single selection, and `stun` selected to begin with.

```
#PICK {p:Select an action:} {o:1} {kill:kill @mob} {kick:kick @mob} {*stun:stun @mob}
```
Shows `kill`, `kick` and `stun` and runs the matching command.

## Differences from cMUD

None.
