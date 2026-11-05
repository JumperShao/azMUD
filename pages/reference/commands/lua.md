---
summary: "Runs a Lua script."
syntax:
  - "#LUA {script}"
categories: [Other languages]
related: ["#CALL", "#EXECUTE", "#MSS"]
---

`#LUA` runs its argument as a Lua script. Use it when a job is easier in Lua than in zScript.

## Parameters

| Parameter | Description |
|---|---|
| `script` | The Lua code. Put it in braces so that `;` and quotes stay inside it. |

## Details

- azMUD runs Lua 5.4. All Lua scripts of a session share one Lua state, so a global variable set by one script is there for
  the next.
- cMUD's `zs` object (`zs.var`, `zs.param`, `zs.cmd` and so on) works, so scripts written for cMUD's Lua should run
  unchanged.

## Examples

```
#LUA {a=1;print("value is",a)}
```
Runs two Lua statements and shows `value is 1`.

## Differences from cMUD

- azMUD adds its own `azmud` table, for example for the map and room types, and the `matches` and `gmcp` tables.
