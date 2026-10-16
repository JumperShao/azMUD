---
summary: "Shows how many seconds are left on the tick timer."
syntax:
  - "#T?"
categories: [Tick timer]
related: ["#TIMER", "#TSET", "#TZERO"]
---

`#T?` writes the time remaining until the next tick to your output window, for example `10 secs`. It shows `0 secs` when the
tick timer is not running.

## Examples

```
#T?
```
Shows the seconds left until the next tick.
