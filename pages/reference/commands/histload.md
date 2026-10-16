---
summary: "Loads the command history from a file."
syntax:
  - "#HISTLOAD filename [append]"
categories: [Files, Session]
related: ["#HISTSAVE", "#HISTORY", "#H-", "#H+"]
---

`#HISTLOAD` reads a file saved by [[#HISTSAVE]], one command per line, into the command history.

## Parameters

| Parameter | Description |
|---|---|
| `filename` | The file, in the session's data folder. |
| `append` | Optional. A non-zero value adds the file's commands to the current history. Otherwise the history is replaced. |

## Details

- Empty lines in the file are skipped.
- A file that is outside the data folder, or has a program extension such as `.exe`, is refused, and a message says so.

## Examples

```
#HISTLOAD myhistory.txt
```
Replaces the history with the commands in `myhistory.txt`.

```
#HISTLOAD myhistory.txt 1
```
Adds them to the history you have now.
