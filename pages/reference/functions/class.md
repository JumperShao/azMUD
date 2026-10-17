---
summary: Tells whether a class or other named setting is enabled.
syntax:
  - "%class(name [, type])"
categories: [Settings, Control]
related: ["%trigger", "%defined", "#CLASS", "#T+", "#T-", "%state"]
---

`%class` reports the state of a class: enabled, disabled, or not there. It is not limited to classes: it works for
any named setting, such as an alias, trigger, button, window or module. The types `window` and `module` find only a window or module class of that name; `class` or no type finds any class.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The name (ID) of the class or setting. A class can also be given by its path (`Combat/Healing`). A trigger is also found by its pattern, a macro by its key and an event handler by its event name. |
| `type` | Optional. The kind of setting to look for: `class`, `window`, `module`, `alias`, `trigger`, `macro` (or `key`), `button`, `variable` (or `var`), `alarm`, `event`, `function` (or `func`), `menu`, `path`, `status`, `gauge`, `tab`, `direction` (or `dir`) or `location` (or `loc`). Case does not matter. Without it, all kinds are searched, classes first. |

## Details

- Returns 1 when the setting is enabled, 0 when it is disabled and -1 when it does not exist.
- A setting inside a class that is disabled counts as disabled.
- A name that matches no setting of the given type gives -1, even when a setting of another type has that name.
- [[%trigger]] is the same function.
- This is not the `%class` variable, which holds the name of the current default class.

## Examples

```
#IF (%class(Combat) = 1) {#SHOW Combat scripts are on}
```
Tests a class.

```
#SHOW %class(heal, trigger)
```
Shows 1, 0 or -1 for a trigger named `heal`.
