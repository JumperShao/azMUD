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
- Returns an empty value when `n` is below 1 or past the end.

## Examples

```
#SHOW %item("Athos|Bertrand|Caesar", 3)
```
Shows `Caesar`.
