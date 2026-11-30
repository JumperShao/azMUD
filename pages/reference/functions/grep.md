---
summary: Returns the lines of an open file that match a pattern.
syntax:
  - "%grep(filenum, pattern [, arguments...])"
categories: [Files, String]
related: ["#FILE", "%read", "%filesize", "%match"]
---

`%grep` searches a file you opened with [[#FILE]] and returns every line that matches. The pattern is a zScript
pattern, as in [[%match]].

## Parameters

| Parameter | Description |
|---|---|
| `filenum` | The file number given to [[#FILE]]. |
| `pattern` | The pattern to look for, for example `*orc*` or `[35]$`. |
| `arguments` | Optional. Extra values that fill in `%3`, `%4`... in the lines found. |

## Details

- Returns a string list of the matching lines, in file order. An empty list means no line matched or the file is not
  open.
- The match ignores case.
- The search starts at the file's read position (after the lines [[%read]] has read) and goes to the end; then the
  position goes back to the top.
- The lines found are expanded with the call's arguments as `%1`, `%2`... (file number, pattern, then the extras), as
  cMUD does: `%grep(1,"3",abc,def)` turns a line `Passed: %3 %4` into `Passed: abc def`.

## Examples

```
#SHOW %grep(1, "[35]$")
```
For a file of the numbers 1 to 99, one per line, shows `3|5|13|15|...|95`.

## Differences from cMUD

None known (checked against the cMUD source).
