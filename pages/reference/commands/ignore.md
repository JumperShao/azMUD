---
summary: "Turns the processing of all triggers off or on."
syntax:
  - "#IGNORE [value]"
categories: [Triggers and events, Control]
related: ["#T+", "#T-", "#GAGON", "#TRIGGER"]
---

While triggers are ignored, no trigger runs, whatever the text. Aliases, keys and everything else still work.

## Parameters

| Parameter | Description |
|---|---|
| `value` | Optional. A true value (`1`) ignores triggers. `0` processes them again. Without it, the state is toggled. |

## Details

- Do not use `#IGNORE` inside a trigger. The results are not what you would expect.
- To turn off particular triggers, use [[#T-]] on a class.

## Examples

```
#IGNORE 1
```
Triggers stop running.

```
#IGNORE
```
Toggles trigger processing.
