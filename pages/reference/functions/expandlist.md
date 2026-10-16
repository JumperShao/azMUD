---
summary: Returns a list written out with a separator of your choice.
syntax:
  - "%expandlist(list [, separator])"
categories: [Lists]
related: ["%expanddb", "%list", "%item", "%numitems"]
---

`%expandlist` replaces the `|` between the items of a string list with another separator.

## Parameters

| Parameter | Description |
|---|---|
| `list` | A string list. |
| `separator` | Optional. The text to put between items. Default is a single space. |

## Details

- Returns the joined text.

## Examples

```
#VAR List {a|b|c}
#SHOW %expandlist(@List, " , ")
```
Shows `a , b , c`.

```
#SHOW %expandlist(@List)
```
Shows `a b c`.
