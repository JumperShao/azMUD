---
summary: Reads a line from a file opened with #FILE.
syntax:
  - "%read(filenum [, line])"
categories: [Files]
related: ["#FILE", "#CLOSE", "%write"]
---

`%read` returns a line of a text file that you opened with [[#FILE]].

## Parameters

| Parameter | Description |
|---|---|
| `filenum` | The number the file was opened with. |
| `line` | Optional. The line to read, counting from 1. 0, or leaving it out, reads the next line after the last one read. |

## Details

- Returns the text of the line. Returns an empty string when the file is not open or the line does not exist (for
  example at the end of the file); check `%ioresult` to tell an empty line from a failure.
- Reading with 0 again and again goes through the file one line at a time.

## Examples

```
#FILE 1 "kagi.txt"
#SAY %read(1, 3)
#CLOSE 1
```
Says the third line of the file `kagi.txt`.

```
#FILE 1 "names.txt"
#SAY %read(1)
#SAY %read(1)
#CLOSE 1
```
Says the first two lines of the file.
