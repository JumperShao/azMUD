---
summary: "Inside an #ONINPUT trigger, stops the command being sent to the MUD."
syntax:
  - "#NOINPUT"
categories: [Triggers and events]
related: ["#ONINPUT", "#GAG", "#SUBSTITUTE", "#SEND"]
---

`#NOINPUT` clears the command that an [[#ONINPUT]] trigger is looking at, so nothing is sent to the MUD for it. Use it
when a command is meant for your own scripts and the MUD should never see it.

## Details

- It only has an effect inside a command input trigger. Elsewhere it does nothing.
- [[#GAG]] in an `#ONINPUT` trigger is different: the command is still sent, and only its echo on your screen is hidden.
- To change a command instead of dropping it, use [[#SUBSTITUTE]].

## Examples

```
#ONINPUT {^target (%w)} {#VAR target %1;#NOINPUT}
```
Typing `target orc` stores `orc` in `@target` and sends nothing to the MUD.

## Differences from cMUD

None. In zMUD, `#GAG` stopped a command inside `#ONINPUT`; since cMUD that is `#NOINPUT`, and azMUD follows cMUD.
