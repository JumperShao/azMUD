---
summary: Returns a string with the first occurrence of a piece of text removed.
syntax:
  - "%remove(text, string)"
categories: [String]
related: ["%replace", "%delete", "%pos"]
---

`%remove` takes the first occurrence of `text` out of `string`. To take out every occurrence, use [[%replace]].

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to remove. |
| `string` | The string to remove it from. |

## Details

- Returns the string without the first occurrence of `text`. When `text` is not found, or empty, the string is
  returned unchanged.
- The match is exact: the case of letters matters.

## Examples

```
#SHOW %remove(bcd, abcdabcd)
```
Shows `aabcd`.
