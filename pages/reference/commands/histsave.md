---
summary: "Saves the command history to a file."
syntax:
  - "#HISTSAVE filename"
categories: [Files, Session]
related: ["#HISTLOAD", "#HISTORY", "#H-", "#H+"]
---

`#HISTSAVE` writes the command history to a file, one command per line. Load it again with [[#HISTLOAD]].

## Parameters

| Parameter | Description |
|---|---|
| `filename` | The file, in the session's data folder. An existing file is replaced. |

## Examples

```
#HISTSAVE myhistory.txt
```
Saves the history to `myhistory.txt`.
