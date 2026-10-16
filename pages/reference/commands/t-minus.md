---
summary: "Disables a class of settings, or a single setting by its name."
syntax:
  - "#T- class|id [type]"
categories: [Settings, Triggers and events]
related: ["#T+", "#CLASS", "#UNCLASS", "#TRIGGER", "#ALIAS", "#STATE"]
---

`#T-` is the opposite of [[#T+]]. Disabled settings stay defined but do nothing until you enable them again.

## Parameters

| Parameter | Description |
|---|---|
| `class` or `id` | The name of a class, or the id of a setting. A trigger without an id is found by its pattern, in double quotes. |
| `type` | Optional. Limits the search to one kind of setting: `class`, `module`, `trigger`, `alias`, `variable`, `alarm`, `macro` (or `key`), `button`, `event`, `function`, `menu`, `tab`, `direction`, `location`, `path`, `status`, `gauge`. |

## Details

- Without `type`, classes are searched first, then the other kinds of settings.
- Nothing is created when there is no match; a warning says so.
- See [[#T+]] for how to write a pattern as the id.

## Examples

```
#T- autosplit
```
Disables the class `autosplit`, and with it every setting in it.

```
#TRIGGER {^You are hungry} {eat bread;#T- hungry} hungry
```
A trigger that switches itself (the class `hungry`) off after it has fired once.
