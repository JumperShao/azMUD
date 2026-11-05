---
summary: "Opens a document, folder or web address with the program your system uses for it."
syntax:
  - "#LAUNCH commandline"
categories: [Sounds and programs, Session]
related: ["#URL", "#IMAGE", "#PLAY"]
---

`#LAUNCH` opens something outside azMUD: a web or mail address, a folder, or a document in your usual editor or viewer.

## Parameters

| Parameter | Description |
|---|---|
| `commandline` | What to open. azMUD looks through the words for a web or mail address, or for a folder or document that exists. A relative file name is looked for in the session's folder. Put the whole thing in quotes when it has spaces. |

## Details

- azMUD never starts programs from a script. Executable files and scripts (`.exe`, `.bat`, `.sh`, `.app`, `.py` and the
  like) are refused with an error, and so is any file that is marked as executable.
- If nothing safe to open is found, the command reports an error.

## Examples

```
#LAUNCH https://example.com/guide
```
Opens the address in your web browser.

```
#LAUNCH "notepad.exe notes.txt"
```
Opens `notes.txt` in your default text editor. `notepad.exe` is ignored: only the document is opened.

## Differences from cMUD

- cMUD runs the program you name. azMUD only opens documents, folders and web or mail addresses, with the program
  your system has chosen for them.
