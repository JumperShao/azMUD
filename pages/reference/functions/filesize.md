---
summary: Returns the number of lines or records in a file opened with #FILE.
syntax:
  - "%filesize(filenum)"
categories: [Files]
related: ["#FILE", "%read", "%write", "%grep"]
---

`%filesize` tells you how many lines (or records) an open file holds, so you can loop over it with [[%read]].

## Parameters

| Parameter | Description |
|---|---|
| `filenum` | The file number you gave [[#FILE]] when you opened the file. |

## Details

- Returns the number of lines in the file, or 0 when the file does not exist or the number is not an open file.

## Examples

```
#LOOP %filesize(1) {#SHOW %read(1, %i)}
```
Shows every record of file 1.
