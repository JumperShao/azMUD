---
summary: Shows a list to choose from and returns the chosen items.
syntax:
  - "%pick(item1, item2, ...)"
categories: [Windows, Misc]
related: ["#PICK", "%prompt", "%yesno", "#FORALL"]
---

`%pick` opens a dialog with a list. You choose one or more items and the function returns what you chose. See
[[#PICK]] for the same dialog as a command.

## Parameters

| Parameter | Description |
|---|---|
| `item1, item2, ...` | The items to show. A list is expanded into its items. |

Some items are options and not entries:

- `p:text` sets the prompt shown above the list.
- `o:1` allows only one choice.
- A `*` at the start of an item selects it at first.
- `caption:value` shows the caption and returns the value.

## Details

- With one item chosen, returns that item. With several, returns them as a list separated by `|`.
- Returns an empty string when you cancel.
- The function waits for your answer. Use it in a statement (`#VAR x %pick(...)`, `#FORALL %pick(...)`); in other
  places it cannot wait, and says so in a warning.
- A client without a user interface warns and returns nothing.

## Examples

```
#VAR mode %pick("p:Pick a mode of communication","o:1","say","ctell","gossip")
```
Asks for one way of speaking and keeps it in `mode`.

```
#FORALL %pick("p:Select whom to answer",@tellList) {tell %i @message}
```
Sends the message to each person chosen from a list.
