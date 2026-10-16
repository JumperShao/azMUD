---
summary: Returns a list without its nth item.
syntax:
  - "%delnitem(list, n)"
categories: [Lists]
related: ["%delitem", "%additem", "%replaceitem", "%item", "%numitems"]
---

`%delnitem` returns a copy of a string list with the item at position `n` removed. The original list is not changed.
Note the order of the arguments: the list comes first, the reverse of [[%delitem]].

## Parameters

| Parameter | Description |
|---|---|
| `list` | A string list, items separated by `\|`. |
| `n` | The position of the item to remove, counting from 1. |

## Details

- Returns the new list. A position below 1 or past the end of the list leaves the list as it was.

## Examples

```
#SHOW %delnitem("a|b|c", 2)
```
Shows `a|c`.

```
#VAR Queue %delnitem(@Queue, 1)
```
Drops the first item of `Queue`.
