---
summary: "Shows the contents of a file opened with #FILE, optionally only the lines that match a pattern."
syntax:
  - "#TYPE filenum [pattern]"
categories: [Files]
related: ["#FILE", "#READ", "#WRITE", "#CLOSE", "#ERASE"]
---

`#TYPE` prints a file in your output window. The file must first be attached to a slot with [[#FILE]].

## Parameters

| Parameter | Description |
|---|---|
| `filenum` | The file slot, from 1 to 10. |
| `pattern` | Optional. Only lines that match this pattern are shown. It uses the same pattern syntax as triggers, and `case` does not matter. |

## Details

- The whole file is shown, from the first line.
- Files must be inside azMUD's data directory.

## Examples

```
#FILE 1 notes.txt
#TYPE 1
```
Shows all of `notes.txt`.

```
#TYPE 1 castle
```
Shows only the lines that contain `castle`.
