---
summary: "Puts the database module in offline mode for scripts."
syntax:
  - "#DBOFFLINE"
categories: [Database]
related: ["#DBONLINE", "#DBLOAD"]
---

In cMUD, offline mode stops database commands from updating the database window. azMUD has no database window, so
both modes behave the same. The command is accepted so that imported scripts run.

## Examples

```
#DBOFFLINE
```
Switches to offline mode.
