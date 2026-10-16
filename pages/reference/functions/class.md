---
summary: Tells whether a class or other named setting is enabled.
syntax:
  - "%class(name [, type])"
categories: [Settings, Control]
related: ["%trigger", "%defined", "#CLASS", "#T+", "#T-", "%state"]
---

`%class` reports the state of a class: enabled, disabled, or not there. It is not limited to classes: it works for
any named setting, such as an alias, trigger, button, window or module.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The name (ID) of the class or setting. |
| `type` | Optional. The kind of setting to look for: `alias`, `trigger`, `macro`, `button`, `path`, `variable`, `status`, `class`, `menu`, `event` or `module`, as in [[#T+]]. Without it, all kinds are searched, classes first. |

## Details

- Returns 1 when the setting is enabled, 0 when it is disabled and -1 when it does not exist.
- A setting inside a class that is disabled counts as disabled.
- `%trigger` is the same function.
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
