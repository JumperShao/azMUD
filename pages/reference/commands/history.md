---
summary: "Lists the last commands you typed, or opens the history window."
syntax:
  - "#HISTORY [show-window]"
categories: [Session, User interface]
related: ["#H-", "#H+", "#HISTSAVE", "#HISTLOAD"]
---

`#HISTORY` (shortest form `#HIS`) shows your recent commands, numbered. The `!` character recalls them.

## Parameters

| Parameter | Description |
|---|---|
| `show-window` | Optional. A non-zero value opens the history window instead of listing the commands. |

## Details

- The list shows up to the last 20 commands, each as `number: command`.
- Typing `!` followed by one of these on the command line runs a command from the history:
    - `!!` is the last command.
    - `!n` is command number `n`.
    - `!text` is the last command that starts with `text`.
- If nothing in the history matches, a message says so and nothing is sent.

## Examples

```
#HISTORY
```
Lists the recent commands.

```
!3
```
Runs command number 3 from the list.
