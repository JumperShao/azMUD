---
summary: Converts a string into a real list or record, with a separator of your choice.
syntax:
  - "%list(string [, separator [, strip-empty]])"
categories: [Lists, Conversion]
related: ["%json", "%expandlist", "%item", "%numitems"]
---

A value like `a|b|c` kept in a string variable is only text. `%list` turns it into a list, and `Key=value|Key=value` into
a record, so you can index it and convert it to JSON.

## Parameters

| Parameter | Description |
|---|---|
| `string` | The text to convert. |
| `separator` | Optional. What separates the items. Default `\|`. |
| `strip-empty` | Optional. 1 drops empty items, so several separators in a row count as one. |

## Details

- Returns the list (or record). A value that is already a list is returned unchanged.

## Examples

```
#VAR s "item1|item2|item3"
#VAR list %list(@s)
#SHOW %json(@list)
```
Shows `["item1","item2","item3"]`.

```
#SHOW %numitems(%list("word1    word2   word3", " ", 1))
```
Shows `3`.
