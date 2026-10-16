---
summary: "Hides the current line and the blank lines that follow it."
syntax:
  - "#GAGSPACE [value]"
categories: [Display, Triggers and events]
related: ["#GAG", "#GAGBLOCK", "#GAGON"]
---

Some MUDs follow a message with blank lines. `#GAGSPACE` in a trigger hides the line that triggered it, and the blank lines
the MUD sends right after it.

## Parameters

| Parameter | Description |
|---|---|
| `value` | Optional. `0` keeps the current line and removes only the blank lines after it. |

## Examples

```
#TRIGGER {^You are hungry} {#GAGSPACE}
```
Hides the hunger message and any empty lines after it.

```
#TRIGGER {^Report:} {#GAGSPACE 0}
```
Keeps the `Report:` line, and removes the blank lines after it.
