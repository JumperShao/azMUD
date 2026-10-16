---
summary: Returns or sets the priority of a setting such as a trigger or an alias.
syntax:
  - "%priority(name [, type [, newvalue]])"
categories: [Settings, Triggers]
related: ["#PRIORITY", "#TRIGGER", "#ALIAS", "#CLASS"]
---

Settings are tried in order of priority. `%priority` returns the priority of a setting and can change it.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The setting's name (its id). |
| `type` | Optional. The kind of setting: `trigger`, `alias`, `variable`, `alarm`, `macro`, `button`, `event`, `function`, `menu`, `class`, `module`, `direction`, `location`, `path`, `status`, `gauge` or `tab`. Use it when two kinds of setting share a name, such as a class and a trigger. Without it, all kinds are searched. |
| `newvalue` | Optional. The new priority. Without it, the priority is only read. |

## Details

- Returns the priority the setting had before the call. When you set a value, the result is the old priority.
- Returns an empty string when no setting has that name.
- Without `type`, the search looks at classes first, then triggers, aliases, variables and the other kinds in the order
  above, and uses the first match.

## Examples

```
#TRIGGER "autosplit" {You get (%d) coins} {split %1}
#CALL %priority("autosplit", "trigger", 10)
```
Gives the trigger `autosplit` priority 10.

```
#SHOW %priority("autosplit")
```
Shows the trigger's priority.

## Differences from cMUD

- Without `type`, cMUD searches the triggers first. aMUD looks at classes first, so give `type` when a class and a
  trigger have the same name.
