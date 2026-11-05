---
summary: Tests whether a string starts with another string.
syntax:
  - "%begins(text, start)"
categories: [String, Comparison]
related: ["%ends", "%left", "%pos"]
---

`%begins` is true when `text` starts with `start`.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to look at. |
| `start` | The beginning to look for. |

## Details

- Returns 1 (true) or 0 (false).
- Upper and lower case are not told apart: `%begins("Hello","he")` is 1.
- An empty `start` is always found.

## Examples

```
#IF %begins(@row,"---=") {#SAY separator}
```
Reacts to a row that begins with `---=`.

```
#TRIGGER {^%w says %x} {#IF %begins(%2,"hello") {#SAY hi}}
```
Checks the start of whatever the trigger matched.

## Differences from cMUD

- An empty `start` is found: `%begins("Hello","")` is 1. cMUD 3.34 gives 0 (while its [[%ends]] gives 1 for an empty ending). azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **String functions' edge cases** (`CmudStringQuirks`) on, and in a package that runs as cMUD.
