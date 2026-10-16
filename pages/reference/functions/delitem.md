---
summary: Returns a list with one item removed.
syntax:
  - "%delitem(item, list)"
categories: [Lists]
related: ["#DELITEM", "%additem", "%delnitem", "%ismember", "%replaceitem"]
---

`%delitem` gives you a copy of a string list without a given item. It does not change the variable that holds the list:
assign the result back to keep it.

## Parameters

| Parameter | Description |
|---|---|
| `item` | The item to remove. Upper and lower case are not told apart. |
| `list` | A string list, with items separated by `\|`: a variable (`@ToDo`) or a literal list in braces. |

## Details

- Returns the new list. If the item appears more than once, only the first is removed; if it is not in the list, the
  list comes back unchanged.
- To remove an item by its position, use [[%delnitem]].

## Examples

```
#VAR ToDo {kill orc|kill goblin|kill orc}
#SHOW %delitem("kill orc",@ToDo)
```
Shows `kill goblin|kill orc`.

```
#VAR ToDo %delitem("kill goblin",@ToDo)
```
Removes the item from the list held in `@ToDo`.
