---
summary: Returns or replaces the session's notes.
syntax:
  - "%charnotes([text])"
categories: [Sessions, Settings]
related: ["%charcomment", "#CHARACTER"]
---

`%charnotes` reads or replaces the Notes field of the current character. Unlike [[%charcomment]], which adds a line,
it sets the whole field.

## Parameters

| Parameter | Description |
|---|---|
| `text` | Optional. The new notes. Without it the notes are only read. |

## Details

- Returns the notes as they are after the call.

## Examples

```
#CALL %charnotes("Level 50 warrior, in the guild since June")
```
Replaces the notes.

```
#SHOW %charnotes
```
Shows them.
