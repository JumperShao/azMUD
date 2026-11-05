---
summary: "Opens the Claude assistant pane, and can send it a message."
syntax:
  - "#CLAUDE [text]"
categories: [Claude, User interface]
related: ["#CMD", "#ALIAS"]
---

`#CLAUDE` is azMUD's own command. It brings up the Claude assistant pane with the cursor in its message box. Claude
can write and explain aliases, triggers and other scripts for the session.

## Parameters

| Parameter | Description |
|---|---|
| `text` | Optional. A message sent to Claude as the next message of the conversation. If Claude is still answering, the message waits in the message box. |

## Details

- It needs the Claude Code command-line tool (the `claude` command). Without it, the command shows that Claude is not
  available and does nothing else.
- The command only opens the conversation. Anything Claude wants to send to the MUD or to add to the session still
  waits for your Allow in the pane. A script that runs `#CLAUDE` cannot approve it.

## Examples

```
#CLAUDE
```
Shows the Claude pane.

```
#CLAUDE write a trigger that eats bread when I'm hungry
```
Sends that request to Claude.

## Differences from cMUD

- cMUD has no such command.
