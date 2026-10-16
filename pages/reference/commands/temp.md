---
summary: "Creates a trigger that fires once and then deletes itself."
syntax:
  - "#TEMP [id] {pattern} {commands} [class] [options]"
categories: [Triggers and events]
related: ["#TRIGGER", "#WAITFOR", "#ALARM", "#UNTRIGGER"]
---

`#TEMP` takes the same arguments as [[#TRIGGER]]; the difference is that the trigger is removed after the first time it
fires. Use it for "the next time this happens" situations.

## Parameters

See [[#TRIGGER]] for the parameters: `id`, `pattern`, `commands`, `class` and `options`.

## Details

- A temporary trigger is deleted after it has run once, including a trigger with several states, which goes after its
  last state.
- With the `alarm` type, `#TEMP` creates a timed alarm that runs once. A time pattern starting with `+` is one as well.
- Use [[#WAITFOR]] when a running script should wait for the line rather than start new commands.

## Examples

```
#TEMP {You failed your cast} {cast @lastspell}
```
Casts the spell again, once, if it fails.

```
#ALIAS hunt {#TEMP {%1 arrives} {kill %1}}
```
An alias: `hunt orc` sets a trigger that attacks when the orc comes.
