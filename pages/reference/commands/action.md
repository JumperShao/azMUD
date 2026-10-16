---
summary: "Runs commands when a line from the MUD matches a pattern; another name for #TRIGGER."
syntax:
  - "#ACTION [id] {pattern} {commands} [class] [options]"
categories: [Triggers and events]
related: ["#TRIGGER", "#CONDITION", "#COLOR", "#CW", "#UNTRIGGER"]
---

`#ACTION` is another name for [[#TRIGGER]], kept from zMUD. It takes the same arguments and creates the same kind of
trigger, so see [[#TRIGGER]] for the pattern syntax, the option list and the multi-state forms.

## Parameters

| Parameter | Description |
|---|---|
| `id` | Optional. A name for the trigger. Using the same id again changes that trigger instead of making a new one. |
| `pattern` | The text to look for in lines from the MUD. |
| `commands` | The commands to run when the pattern matches. |
| `class` | Optional. The class the trigger is created in. The default is the current class. |
| `options` | Optional. A list of trigger options such as `nocr`, `prompt`, `case` or `regex`. |

## Details

- With no arguments, `#ACTION` lists all triggers.
- A trigger with the option `alarm` is created as a timed trigger, the same as [[#ALARM]].

## Examples

```
#ACTION {You get (%d) coins} {#ADD gold %1}
```
Adds the number of coins to the variable `gold` each time you pick some up.

```
#ACTION hungry {You are hungry} {eat bread}
```
A named trigger. Repeating the command with the id `hungry` replaces it.
