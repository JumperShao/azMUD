---
summary: Returns a list with one item replaced.
syntax:
  - "%replaceitem(item, n, list)"
categories: [Lists]
related: ["%item", "%additem", "%delnitem", "%push", "%pop"]
---

`%replaceitem` swaps the nth item of a list for another item and returns the new list. The variable that held the
list is not changed, so assign the result back.

## Parameters

| Parameter | Description |
|---|---|
| `item` | The new item. |
| `n` | The position of the item to replace, counting from 1. |
| `list` | The list, items separated by `|`. |

## Details

- Returns the list with item `n` replaced.
- When `n` is one more than the number of items, the item is added at the end.
- Any other position (0, negative, or further past the end) leaves the list unchanged.

## Examples

```
#VAR ToDo {kill orc|kill goblin|kill orc}
#SHOW %replaceitem("kill dwarf", 1, @ToDo)
```
Shows `kill dwarf|kill goblin|kill orc`.

```
#VAR ToDo %replaceitem("rest", 4, @ToDo)
```
Adds `rest` as a fourth item of a three-item list.
