---
summary: Returns the lines of an open file that match a pattern.
syntax:
  - "%grep(filenum, pattern)"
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

## Details

- Returns a string list of the matching lines, in file order. An empty list means no line matched or the file is not
  open.
- The match ignores case.

## Examples

```
#SHOW %grep(1, "[35]$")
```
For a file of the numbers 1 to 99, one per line, shows `3|5|13|15|...|95`.
