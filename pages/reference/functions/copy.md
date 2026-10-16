---
summary: Returns part of a string.
syntax:
  - "%copy(text, start [, length])"
categories: [String, Extraction]
related: ["%left", "%right", "%delete", "%insert", "%pos", "%word"]
---

`%copy` returns a piece of a string, starting at a character position and taking a number of characters. Positions start
at 1.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The string to take the piece from. |
| `start` | The position of the first character to take, counting from 1. A negative number counts from the end: -1 is the last character. |
| `length` | Optional. How many characters to take. Without it, everything to the end is returned. |

## Details

- Returns the piece. It is cut short at the end of the string, and is an empty string when `start` is past the end or
  `length` is 0 or negative.
- A `start` of 0 is the same as 1. A negative `start` that reaches past the beginning starts at the first
  character: `%copy("abcdef",-10,2)` is `ab`.

## Examples

```
#SHOW %copy("abcdef",2,3) %copy("abcdef",2) %copy("abcdef",-1)
```
Shows `bcd bcdef f`.

```
#SHOW [%copy("abcdef",10,2)]
```
Shows `[]`.
