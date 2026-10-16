---
summary: Returns the opposite of a direction, such as s for n.
syntax:
  - "%reversedir(direction [, full])"
categories: [Paths, Exits, Automapper]
related: ["%pathreverse", "%roomexit", "%roomlink"]
---

`%reversedir` returns the direction that undoes a move: south for north, down for up, and so on, as your direction
settings define.

## Parameters

| Parameter | Description |
|---|---|
| `direction` | A direction, as its letter (`n`) or its command (`north`). |
| `full` | Optional. When it is 1 (or any value that is not 0), returns the full command (`south`) and not the letter. |

## Details

- Returns the opposite direction as its letter, or its full command when `full` is set.
- Returns an empty string when the text is not one of your directions, or when the direction has no opposite.

## Examples

```
#SHOW %reversedir(north)
```
Shows `s`; `%reversedir(n)` gives the same.

```
#SHOW %reversedir(north, 1)
```
Shows `south`.
