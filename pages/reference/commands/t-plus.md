---
summary: "Enables a class of settings, or a single setting by its name."
syntax:
  - "#T+ class|id [type]"
categories: [Settings, Triggers and events]
related: ["#T-", "#CLASS", "#UNCLASS", "#TRIGGER", "#ALIAS", "#STATE"]
---

`#T+` turns settings on. Give it the name of a class and everything in the class is enabled, or give it the name of one
trigger, alias, alarm or other setting. Together with [[#T-]] it is the usual way to switch groups of triggers on and off
from a script.

## Parameters

| Parameter | Description |
|---|---|
| `class` or `id` | The name of a class (a class path such as `Combat/Spells` also works), or the id of a setting. A trigger without an id is found by its pattern. |
| `type` | Optional. Limits the search to one kind of setting, for when a class and a setting share a name: `class`, `module`, `trigger`, `alias`, `variable`, `alarm`, `macro` (or `key`), `button`, `event`, `function`, `menu`, `tab`, `direction`, `location`, `path`, `status`, `gauge`. |

## Details

- Without `type`, classes are searched first, then the other kinds of settings, and the first match is enabled.
- Enabling a class does not enable settings inside it that are disabled on their own.
- Nothing is created when there is no match: a warning says that the class or setting was not found. Use [[#CLASS]] to
  create a class.
- To name a trigger by its pattern, put the pattern in double quotes. Inside the quotes a `~` must be doubled:
  the pattern `^Really quit~?` is written `"^Really quit~~?"`.

## Examples

```
#T+ autosplit
```
Enables the class `autosplit`, so the settings in it work again.

```
#T+ "^By what name do you wish to be known~~?"
```
Enables the trigger with that pattern.

```
#T+ heal trigger
```
Enables the trigger named `heal`, even if there is also a class with that name.
