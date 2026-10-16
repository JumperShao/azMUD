---
summary: Returns the number of items in a list.
syntax:
  - "%numitems(list [, delimiter [, compress]])"
categories: [Lists]
related: ["%item", "%additem", "%delitem", "%numwords", "%numkeys"]
---

`%numitems` counts the items of a list. Items are separated by `|` unless you give another delimiter.

## Parameters

| Parameter | Description |
|---|---|
| `list` | The list to count. |
| `delimiter` | Optional. The text that separates items. Without it, items are separated by `|`. |
| `compress` | Optional. When it is not 0, repeated delimiters count as one, so empty items are not counted. |

## Details

- Returns the number of items. An empty list has 0 items.
- With a database variable (a record) as the list, returns the number of its keys.

## Examples

```
#SHOW %numitems(Athos|Bertrand|Caesar)
```
Shows `3`.

```
#SHOW %numitems("a,b,,c", ",")
```
Shows `4`: the empty item counts.

```
#SHOW %numitems("a,b,,c", ",", 1)
```
Shows `3`.
