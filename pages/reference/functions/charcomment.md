---
summary: Returns the session's notes, or adds a line to them.
syntax:
  - "%charcomment([text])"
categories: [Sessions, Settings]
related: ["%charnotes", "#CHARACTER"]
---

`%charcomment` works with the Notes field of the current character. Calling it adds a line to the notes, one call at
a time. [[%charnotes]] replaces the whole field instead.

## Parameters

| Parameter | Description |
|---|---|
| `text` | Optional. A line to add at the end of the notes. An empty string `""` clears the notes. Without it the notes are only read. |

## Details

- Returns the notes as they are after the call, with one line per entry.

## Examples

```
#CALL %charcomment("This is my first comment")
#CALL %charcomment("This is the second line")
#SHOW %charcomment
```
Shows both lines.

```
#CALL %charcomment("")
```
Clears the notes.
