---
summary: Tests whether a list contains an item and returns its position.
syntax:
  - "%ismember(item, list)"
categories: [Lists, Comparison]
related: ["%item", "%numitems", "%additem", "%delitem", "%dups"]
---

`%ismember` looks an item up in a string list.

## Parameters

| Parameter | Description |
|---|---|
| `item` | The text to look for. |
| `list` | A string list, items separated by `\|`. |

## Details

- Returns the item's position in the list, counting from 1, or 0 when it is not there. As 0 is false and a position
  is true, it works directly as a condition.
- The match ignores case and must be of the whole item. When the item is in the list more than once, the first position is returned.

## Examples

```
#SHOW %ismember("abc", "def|ghi jk|abc")
```
Shows `3`.

```
#IF (%ismember(%1, @Friends)) {#SHOW %1 is a friend}
```
Uses the result as a condition: any position is true, 0 is false.
