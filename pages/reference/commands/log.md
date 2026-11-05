---
summary: "Starts logging the session to a file, or switches logging off."
syntax:
  - "#LOG [filename [new]]"
categories: [Session, Files]
related: ["#WRITELOG", "#GAGLOG"]
---

A log is a file that gets a copy of everything shown in the session. `#LOG` with a file name starts one. With no
arguments it toggles: it stops the log if one is running, and starts one in a new dated file if not.

## Parameters

| Parameter | Description |
|---|---|
| `filename` | Optional. The log file. A relative name is in the session's log folder. Without it, azMUD makes a dated file name. |
| `new` | Optional. The word `new` replaces an existing file. Otherwise new text is added to the end of it. |

## Details

- The format follows the extension: `.htm` and `.html` give HTML, `.ans` and `.ansi` keep the ANSI colour codes, and
  anything else is plain text, or ANSI if you turned on ANSI colour in the log preferences.
- If the file cannot be opened, an error says so and nothing is logged.
- To keep a line out of the log, use [[#GAGLOG]] in a trigger. To add text of your own, use [[#WRITELOG]].

## Examples

```
#LOG test.txt
```
Logs to `test.txt`, adding to it if it exists.

```
#LOG session.html new
```
Starts a fresh HTML log.

```
#LOG
```
Toggles logging.
