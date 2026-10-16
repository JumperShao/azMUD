---
summary: Returns a string with some characters taken out.
syntax:
  - "%delete(text, start, count)"
categories: [String]
related: ["%copy", "%insert", "%remove", "%replace", "%left", "%right"]
---

`%delete` removes a run of characters from a string and returns what is left. Positions start at 1.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The string to take characters out of. |
| `start` | The position of the first character to remove, counting from 1. |
| `count` | How many characters to remove. |

## Details

- Returns the shortened string. The original is not changed.
- A `count` that goes past the end removes everything from `start` on. A `start` past the end changes nothing.

## Examples

```
#SHOW %delete("abcdef",2,3)
```
Shows `aef`.

```
#VAR line %delete(@line,1,4)
```
Takes the first four characters off `@line`.
