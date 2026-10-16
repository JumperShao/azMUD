---
summary: Returns a list with an item added at the front.
syntax:
  - "%push(item, list)"
categories: [Lists]
related: ["%pop", "%additem", "%delitem", "%replaceitem"]
---

`%push` puts an item at the beginning of a list. It returns the new list and does not change the variable that held the
old one, so you assign the result back.

## Parameters

| Parameter | Description |
|---|---|
| `item` | The item to add. |
| `list` | The list, items separated by `|`. |

## Details

- Returns the list with `item` as its first item.
- [[%pop]] takes the first item off a list variable again.

## Examples

```
#VAR List {b|c}
#VAR List %push("a", @List)
#SHOW @List
```
Shows `a|b|c`.
