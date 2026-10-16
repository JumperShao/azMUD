---
summary: "Restarts the tick timer's countdown without changing its length."
syntax:
  - "#TZERO"
categories: [Tick timer]
related: ["#TIMER", "#TSET", "#T?"]
---

`#TZERO` sets the tick timer back to a full interval, which is what you want when the MUD has ticked early, for
example because of an event that resets the tick. The interval itself stays as it was. It has no effect while the timer is stopped.

## Examples

```
#TRIGGER {The sun rises} {#TZERO}
```
Restarts the countdown at dawn.
