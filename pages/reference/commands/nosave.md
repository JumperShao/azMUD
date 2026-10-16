---
summary: "Stops a setting being saved to your profile, or starts saving it again."
syntax:
  - "#NOSAVE name [value] [type]"
categories: [Settings, Variables]
related: ["#VARIABLE", "#TEMPVAR", "#UPDATE"]
---

Some variables change many times a second (a countdown, the current hit points) and are of no use after you
disconnect. `#NOSAVE` keeps such a setting out of the saved profile, so changes to it cost nothing to store and are lost
when the session ends.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The setting to stop saving. A leading `@` is ignored. |
| `value` | Optional. Missing or `0` stops saving. Any other non-zero value saves the setting again. |
| `type` | Optional. The kind of setting (`variable`, `alias`, `trigger`, `path`, `macro`, `event`...) when the same name is used by more than one kind. Without it, a variable of that name is looked for first. |

## Details

- If no setting matches, a warning is shown and nothing changes.
- The current value is kept while the session runs. On the next start the setting has the value it had when it was last
  saved.
- A variable that has a default value (the Use Default option) is never saved.

## Examples

```
myvar = 0;#NOSAVE myvar;myvar = 1
```
`myvar` is saved as `0`: the later change to `1` is not stored.

```
#NOSAVE myvar 1;myvar = 2
```
Saving is switched on again, so `2` is stored.

## Differences from cMUD

None.
