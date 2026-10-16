---
summary: "Reads the numbers of your MUD prompt into variables."
syntax:
  - "#SETPROMPT \"text\" varname [varname...]"
categories: [Triggers and events, Variables]
related: ["#TRIGGER", "#REGEX", "#SHOWPROMPT"]
---

Most MUD prompts show your hit points, mana and moves. `#SETPROMPT` makes a fast built-in trigger that takes those
numbers out of every prompt and stores them in variables you name, so gauges and scripts can use them.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text the prompt line starts with. A line that does not start with it is not a prompt for this command. |
| `varname` | One or more variables, written without `@`. The first number of the prompt goes into the first variable, the second number into the second, and so on. |

## Details

- Every number in the prompt counts, in order, including the maximums if the prompt shows them.
- If the prompt has no fixed text at the start, use a normal [[#TRIGGER]] or [[#REGEX]] with a pattern for the whole
  prompt.

## Examples

```
#SETPROMPT "<" hp maxhp mana maxmana mv maxmv
```
For a prompt such as `<100/150hp 50/60ma 90/100mv>`, sets `@hp` to 100, `@maxhp` to 150, `@mana` to 50 and so on.

```
#SETPROMPT "[" hp mana
```
For a prompt such as `[100 50]`.

## Differences from cMUD

None.
