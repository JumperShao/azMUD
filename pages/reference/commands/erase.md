---
summary: "Deletes the file open in a #FILE slot from the disk."
syntax:
  - "#ERASE filenum"
categories: [Files]
related: ["#FILE", "#CLOSE", "#WRITE"]
---

## Parameters

| Parameter | Description |
|---|---|
| `filenum` | The slot number of a file opened with [[#FILE]]. |

## Details

- Files are limited to the data directory, as with [[#FILE]].

## Examples

```
#FILE 1 old.log
#ERASE 1
```
Opens `old.log` and deletes it.
