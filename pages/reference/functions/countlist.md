---
summary: Returns a record that counts how many times each item occurs in a list.
syntax:
  - "%countlist(list)"
categories: [Lists, Records]
related: ["%dups", "%numitems", "%ismember", "%dbkeys", "%dbvalues", "#LOOPDB"]
---

`%countlist` tallies a string list: it returns a record with one key for each different item, whose value is the number
of times that item appears.

## Parameters

| Parameter | Description |
|---|---|
| `list` | A string list, with items separated by `\|`: a variable (`@ToDo`) or a literal list in braces. |

## Details

- Returns the record. The keys are in the order the items first appear.
- Items that differ only in upper and lower case count as the same item (record keys are not case sensitive); the
  key keeps the first spelling.
- An empty list gives an empty record.

## Examples

```
#VAR ToDo {kill orc|kill goblin|kill orc}
#SHOW %countlist(@ToDo)
```
Shows `kill orc=2|kill goblin=1`.

```
#LOOPDB %countlist(@ToDo) {#SHOW %key %val}
```
Shows `kill orc 2`, then `kill goblin 1`.
