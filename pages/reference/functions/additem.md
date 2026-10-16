---
summary: Returns a list with an item added to the end.
syntax:
  - "%additem(item, list)"
categories: [Lists]
related: ["#ADDITEM", "%delitem", "%push", "%ismember", "%numitems"]
---

`%additem` gives you a copy of a string list with one more item on the end. It does not change the variable that holds
the list: assign the result back to keep it.

## Parameters

| Parameter | Description |
|---|---|
| `item` | The item to add. |
| `list` | A string list, with items separated by `\|`: a variable (`@ToDo`) or a literal list in braces. |

## Details

- Returns the new list. Duplicates are allowed, so adding an item that is already there adds it again. [[#ADDITEM]] is the
  command that changes the variable itself, and it leaves the list alone when the item is already in it.
- To add an item at the front instead, use [[%push]].
- The original variable is not touched.

## Examples

```
#VAR ToDo {kill orc|kill goblin}
#SHOW %additem("kill orc",@ToDo)
```
Shows `kill orc|kill goblin|kill orc`. `@ToDo` is unchanged.

```
#VAR ToDo %additem("loot corpse",@ToDo)
```
Adds an item to the list held in `@ToDo`.
