---
summary: Runs commands and returns the text they would have sent to the MUD.
syntax:
  - "%exec(commands [, commands ...])"
categories: [Control, Misc]
related: ["%eval", "%expand"]
---

`%exec` runs a string as script commands, but instead of sending the output to the MUD it collects it and returns it
as a list. Use it to capture what a block of commands would send.

## Parameters

| Parameter | Description |
|---|---|
| `commands` | The commands to run, as text. Give several arguments to run several strings in turn. |

## Details

- Returns a string list (items separated by `\|`) of everything the commands would have sent to the MUD, one item per
  command sent.
- The commands run when `%exec` is called, so keep the string quoted.

## Examples

```
#SHOW %exec("#LOOP 4 {#IF (%mod(%i,2)) {odd} {even}}")
```
Shows `odd|even|odd|even`.
