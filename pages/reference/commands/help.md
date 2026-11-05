---
summary: "Opens the help on a command, or the help contents."
syntax:
  - "#HELP [command]"
categories: [Session, User interface]
related: ["#HISTORY", "#CMD"]
---

`#HELP` opens the help window. With a command name, it opens the help for that command.

## Parameters

| Parameter | Description |
|---|---|
| `command` | Optional. The command to look up, with or without the `#`. Without it, the contents are shown. |

## Details

- If the help window has no topics, azMUD opens the online help in your web browser instead.
- Without a user interface (for example when a script runs headless), `#HELP command` writes the command's name, its
  shortest abbreviation and its parameters to the output.

## Examples

```
#HELP alias
```
Shows the help for `#ALIAS`.
