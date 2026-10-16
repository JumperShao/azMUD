---
summary: "Opens a file in one of ten numbered slots for reading and writing, or lists the open files."
syntax:
  - "#FILE [number filename]"
categories: [Files]
related: ["#WRITE", "#READ", "#CLOSE", "#ERASE", "#TYPE", "#RESET", "%ioresult"]
---

`#FILE` attaches a file to a slot number. The other file commands, [[#WRITE]], [[#READ]], [[#CLOSE]], [[#ERASE]] and
[[#TYPE]], then use the slot number. There are ten slots:

- Slots 1 to 5 are text files: you read them line by line and write by appending.
- Slots 6 to 10 are record files: you read and write a line by its record number.

## Parameters

| Parameter | Description |
|---|---|
| `number` | The slot, 1 to 10. |
| `filename` | The file. It is created when you first write to it. |

With no parameters, `#FILE` lists the open files and their slots.

## Details

- Opening a slot that is already open replaces the file in it.
- Files must be in the session's data folder. A name that leads outside it is refused with a warning.
- Files ending in `.exe`, `.dll`, `.hlp`, `.mud`, `.pkg`, `.com`, `.bat` or `.cmd` are refused.
- [[%ioresult]] holds 0 after a file command that worked, and another number when it failed.

## Examples

```
#FILE 1 test.txt
#WRITE 1 "first line"
#WRITE 1 "second line"
#CLOSE 1
```
Appends two lines to `test.txt`.

```
#FILE 6 items.dat
#WRITE 6 "sword" 3
```
Opens a record file and sets record 3 to `sword`.

```
#FILE
```
Lists the files that are open.
