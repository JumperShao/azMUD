---
summary: "Closes a file opened with #FILE, or closes a window."
syntax:
  - "#CLOSE filenum"
  - "#CLOSE windowname"
categories: [Files, Windows]
related: ["#FILE", "#ERASE", "#WRITE", "#MAKEWINDOW"]
---

`#CLOSE` closes either an open file or a window, depending on what you give it.

## Parameters

| Parameter | Description |
|---|---|
| `filenum` | A whole number: the file slot used with [[#FILE]]. |
| `windowname` | Any other text: the name of a window to close. |

## Details

- A number always means a file, so a window cannot be closed by a numeric name.

## Examples

```
#CLOSE 1
```
Closes file slot 1.

```
#CLOSE Tell
```
Closes the window called `Tell`.
