---
summary: Returns a list with duplicate items removed.
syntax:
  - "%dups(list)"
categories: [Lists]
related: ["%sort", "%ismember", "%countlist", "%additem"]
---

`%dups` removes repeated items from a string list. The first copy of each item stays and the order is kept.

## Parameters

| Parameter | Description |
|---|---|
| `list` | A string list, items separated by `\|`. |

## Details

- Returns the new list. The original is not changed.
- Items are compared without regard to case: `Bob` and `bob` count as the same item, and the first one is kept.

## Examples

```
#SHOW %dups(Athos|Bertrand|Caesar|Bertrand|Caesar|Bertrand)
```
Shows `Athos|Bertrand|Caesar`.
