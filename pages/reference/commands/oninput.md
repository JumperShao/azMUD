---
summary: "Creates a trigger that fires on the commands you type, before they are sent."
syntax:
  - "#ONINPUT [id] {pattern} {commands} [class] [options]"
categories: [Triggers and events]
related: ["#NOINPUT", "#GAG", "#SUBSTITUTE", "#TRIGGER", "#REGEX", "#SEND"]
---

A normal trigger watches the MUD's output. `#ONINPUT` watches what you type (and what scripts send with [[#SEND]]).
Use it to rewrite a command, to add shortcuts, or to keep a command from reaching the MUD.

## Parameters

| Parameter | Description |
|---|---|
| `id` | Optional. A name for the trigger, so you can find, change or remove it later. |
| `pattern` | The pattern the command is tested against. The pattern syntax is the one of [[#TRIGGER]]. |
| `commands` | What to run when the pattern matches. |
| `class` | Optional. The class the trigger is stored in. |
| `options` | Optional. The trigger options of [[#TRIGGER]] (`case`, `stop`, `pri=n`, `prompt`...). |

## Details

- The commands you type are split at `;` before input triggers run, so each part is tested on its own.
- The commands of the trigger **replace** what you typed.
- Inside the trigger, [[#SUBSTITUTE]] changes part of the command, [[#GAG]] hides its echo on your screen (it is still
  sent), and [[#NOINPUT]] stops it being sent.
- Captures `(%w)` and `%1`..`%99` work as in other triggers.

## Examples

```
#ONINPUT {^h$} {cast 'heal'}
```
Typing `h` sends `cast 'heal'` instead.

```
#ONINPUT {^target (%w)} {#VAR target %1;#NOINPUT}
```
Typing `target orc` only sets a variable and sends nothing.

```
#ONINPUT {^tell } {#GAG}
```
Tells you type are sent, but not echoed on your screen.

## Differences from cMUD

None.
