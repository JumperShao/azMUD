---
summary: Returns the nth item of a list, or the nth value of a record.
syntax:
  - "%item(list, n)"
categories: [Lists, Extraction]
related: ["%numitems", "%ismember", "%delnitem", "%dbkey", "%word"]
---

`%item` picks one entry out of a string list. It also reads a record (database variable) by position.

## Parameters

| Parameter | Description |
|---|---|
| `list` | A string list, items separated by `\|`, or a record. |
| `n` | The position, counting from 1. |

## Details

- Returns the item, or the value when `list` is a record (use [[%dbkey]] for the key).
- Returns an empty string when `n` is below 1 or past the end, and for an empty list.

## Examples

```
#SHOW %item("Athos|Bertrand|Caesar", 3)
```
Shows `Caesar`.

```
#SHOW %item("Name=Zugg|Race=Dwarf", 2)
```
Shows `Dwarf`, the value of the record's second key.

```
#SHOW %item("a|b", 5)
```
Shows an empty line: the list has only two items.
