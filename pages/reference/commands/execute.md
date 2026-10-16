---
summary: "Expands its argument, then runs the result as a script."
syntax:
  - "#EXECUTE commands"
categories: [Control]
related: ["#EXPAND", "#CALL", "%exec", "#FORALL"]
---

`#EXECUTE` (shortest form `#EXE`) takes text, expands the variables and functions in it, and runs what comes out as a
command line. It is how a script runs a command that it has built up in a variable or list item.

## Parameters

| Parameter | Description |
|---|---|
| `commands` | The text to run. It can hold several commands separated by `;`. If you give several arguments, they are joined with spaces. |

## Details

- The text is expanded first, then parsed and run each time, so `#EXECUTE` is slower than writing the commands
  out.
- Never run text that came from the MUD without checking it. In a trigger, anchor the pattern with `^` so that other
  players cannot make the line match.

## Examples

```
#TRIGGER {^Zugg tells you '(*)'} {#EXEC %1}
```
Runs whatever Zugg tells you, as a command. Only do this with a name you trust.

```
#FORALL @SomeList {#EXEC %i}
```
Runs each item of a list as a command.
