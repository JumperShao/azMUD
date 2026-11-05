---
summary: "Shows text as if it had come from the MUD, so triggers fire on it."
syntax:
  - "#SHOW text"
categories: [Display]
related: ["#SAY", "#PRINT", "#SHOWPROMPT", "#SHOWTABLE", "#FIRE"]
---

`#SHOW` displays text and processes it exactly as if the MUD had sent it. Triggers, colour and MXP all apply. Use it to
test your triggers, or when a script's output should be handled like MUD output.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to show: everything after the command. Variables and functions in it are expanded, and quotes around parts of it are removed. Use `%crlf` for new lines. |

## Details

- Because the text goes through triggers, a trigger that uses `#SHOW` on text it matches itself can loop forever. azMUD
  stops nested `#SHOW` after a fixed depth, with an error. Use [[#SAY]] or [[#PRINT]] when triggers must not see the text.
- When the script runs for a named window (typed in that window's command line, or run with [[#EXECWIN]]), the text is shown
  in that window and is not processed as MUD input.

## Examples

```
#SHOW You have @gold coins
```
Shows the line, and any trigger on `coins` fires.

```
#LOOPDB @rec {#SHOW %key "=" %val}
```
Shows each key and value of a record on its own line, such as `Name = Zugg`.

## Differences from cMUD

- A braced value that lists a key or item reference only builds the list: `{X|@t.hp}` is `X|50`. In cMUD 3.34 it also adds the other items to that member, so `t.hp` becomes `50|X` and so does the list. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **{X|@t.hp} changes @t.hp** (`CmudListInPlace`) on, and in a package that runs as cMUD.
