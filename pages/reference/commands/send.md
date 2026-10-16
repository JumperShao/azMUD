---
summary: "Sends text, or the lines of a file, to the MUD as if you had typed them."
syntax:
  - "#SEND text"
  - "#SEND filename"
categories: [Session]
related: ["#SENDRAW", "#SENDPROMPT", "#ONINPUT", "#CR", "#SAY"]
---

`#SEND` sends a command to the MUD. It is what scripts do when you write a command on a line of its own; use `#SEND` to
do it explicitly, for text that would otherwise be read as a command or alias, or to send a whole file.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to send. A new line is added. Quotes around it are not sent. |
| `filename` | A file in the data folder. Each of its lines is sent in turn. Used when the text is a single word that names an existing file. |
| `prefix`, `suffix` | cMUD adds these to the start and end of each line of a file. aMUD accepts them but does not use them yet (see below). |

## Details

- The text is sent as if typed: it is echoed on your screen (if local echo is on), and [[#ONINPUT]] triggers see it.
  [[#SENDRAW]] sends without any of that.
- Text of more than one line is sent line by line.
- If the first argument is not the name of a file in the data folder, it is simply sent as text.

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

- The `prefix` and `suffix` arguments of the file form are not applied: each line of the file is sent as it is.
- zMUD's `#SEND` did not echo. As in cMUD, `#SEND` does, and [[#SENDRAW]] is the command that does not.
