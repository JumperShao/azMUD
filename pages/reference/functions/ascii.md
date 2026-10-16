---
summary: Returns the character code of the first character of a string.
syntax:
  - "%ascii(text)"
categories: [Conversion, String]
related: ["%char", "%hexstr"]
---

`%ascii` gives the number of a character: `A` is 65, `a` is 97. [[%char]] does the reverse.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text. Only its first character counts. |

## Details

- Returns the character code, a number.
- Returns 0 for an empty string.

## Examples

```
#SHOW %ascii("A") %ascii("a")
```
Shows `65 97`.

```
#IF (%ascii(@key) < 32) {#SHOW control character}
```
Tests for a control character.
