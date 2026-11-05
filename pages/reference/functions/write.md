---
summary: Writes a value to an open file and returns it.
syntax:
  - "%write(file, text [, record])"
categories: [Files]
related: ["#WRITE", "#FILE", "%read", "#CLOSE", "%ioresult"]
---

`%write` is the function form of [[#WRITE]]. It writes to a file you opened with [[#FILE]], and gives back the text
you wrote, so you can write and use a value in one step.

## Parameters

| Parameter | Description |
|---|---|
| `file` | The file number, from 1 to 10, that you opened with `#FILE`. |
| `text` | The value to write. |
| `record` | Optional. For record files (numbers 6 to 10), the record to replace, counting from 1. `0` or no value adds the record at the end. |

## Details

- Returns the text you passed, whether or not the write worked. Check [[%ioresult]] (`0` means it worked).
- Files 1 to 5 are text files: the text is always added at the end as a new line, and `record` is ignored.
- Files 6 to 10 are record files with one record per line. A `record` number past the end of the file adds empty
  records to reach it.
- Files can only be inside azMUD's data directory, and program or package files (`.exe`, `.dll`, `.mud`, `.pkg` and
  similar) are refused.

## Examples

```
#FILE 1 chatlog.txt
#CALL %write(1, %concat(%time("hh:nn"), " ", %line(0)))
```
Adds the current line, with the time, to `chatlog.txt`.

```
#FILE 6 notes.dat
#CALL %write(6, "new", 2)
```
Replaces record 2 of `notes.dat` with `new`.

## Differences from cMUD

- None.
