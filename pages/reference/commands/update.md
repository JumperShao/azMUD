---
summary: "Redraws a button or status item whose text depends on variables or functions."
syntax:
  - "#UPDATE id"
categories: [User interface]
related: ["#BUTTON", "#STATUS", "#STWIN", "#GAUGE"]
---

Button captions and status items can contain variables and function calls. Some of those do not notice by themselves when
their value changes. `#UPDATE` makes aMUD work the text out again and redraw it.

## Parameters

| Parameter | Description |
|---|---|
| `id` | The id of a button or status item. If it is the name of a class, every item in the class is updated. |

## Details

- The status bar is redrawn as well.

## Examples

```
#STATUS {Time: %time} "" time
#UPDATE time
```
Redraws the status item whose id is `time`, so the clock shows the current time.
