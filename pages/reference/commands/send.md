---
summary: "Sends text, or the lines of a file, to the MUD as if you had typed them."
syntax:
  - "#SEND text"
  - "#SEND filename [prefix] [suffix]"
categories: [Session]
related: ["#SENDRAW", "#SENDPROMPT", "#ONINPUT", "#CR", "#SAY"]
---

`#SEND` sends text to the MUD. The text is not run as a script: aliases and `#` commands in it are not expanded, so
`#SEND` is how you send text that would otherwise be read as a command or alias. It can also send a whole file.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to send: everything after the command, with variables and functions expanded. Quotes around it are not sent. |
| `filename` | A file in the data folder. Each of its lines is sent in turn. The file form is used when the first argument (a single word) names an existing file. |
| `prefix`, `suffix` | Optional, with a file. Added before and after each line, exactly as written. |

## Details

- The text is sent as if typed: it is echoed on your screen (if local echo is on), and [[#ONINPUT]] triggers see it.
  [[#SENDRAW]] sends without any of that.
- Text of more than one line is sent line by line. The lines of a file are sent as they are, not run as scripts.
- `#SEND file [prefix] [suffix]` adds the prefix before and the suffix after each line exactly as written; use `{tell zugg }` with a trailing space for `tell zugg <line>`.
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

```
#SEND notes.txt {tell zugg }
```
Sends each line of `notes.txt` as `tell zugg <line>`.

## Differences from cMUD

- zMUD's `#SEND` did not echo. As in cMUD, `#SEND` does, and [[#SENDRAW]] is the command that does not.
