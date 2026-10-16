---
summary: "Sends text, or the lines of a file, to the MUD as if you had typed them."
syntax:
  - "#SEND text"
  - "#SEND filename"
categories: [Session]
related: ["#SENDRAW", "#SENDPROMPT", "#ONINPUT", "#CR", "#SAY"]
---

`#SEND` sends text to the MUD. The text is not run as a script: aliases and `#` commands in it are not expanded, so
`#SEND` is how you send text that would otherwise be read as a command or alias. It can also send a whole file.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to send: everything after the command, with variables and functions expanded. Quotes around it are not sent. |
| `filename` | A file in the data folder. Each of its lines is sent in turn. The file form is used when the text is a single word (no spaces) that names an existing file. |

## Details

- The text is sent as if typed: it is echoed on your screen (if local echo is on), and [[#ONINPUT]] triggers see it.
  [[#SENDRAW]] sends without any of that.
- Text of more than one line is sent line by line. The lines of a file are sent as they are, not run as scripts.
- If the text is not the name of a file in the data folder, it is simply sent as text.
- When you are not connected, nothing is sent and an error says so.

## Examples

```
#SEND "hello there"
```
Sends `hello there`. The quotes are not sent.

```
#SEND recall
```
Sends `recall`.

```
#SEND notes.txt
```
Sends each line of `notes.txt`, one after the other.

## Differences from cMUD

- cMUD's file form takes a prefix and a suffix to add to each line (`#SEND notes.txt {tell zugg}`). aMUD has no such
  arguments: text with a space in it is never read as a file name, so that line is sent to the MUD as text.
- zMUD's `#SEND` did not echo. As in cMUD, `#SEND` does, and [[#SENDRAW]] is the command that does not.
