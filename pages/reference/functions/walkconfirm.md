---
summary: Returns 1 when the current step of a slow walk has been confirmed, and can set that flag.
syntax:
  - "%walkconfirm([value])"
categories: [Speedwalking]
related: ["#OK", "#STEP", "#WALK", "%walkmode", "%walkactive"]
---

In slow walk mode azMUD sends one step and waits for you to confirm it, with [[#OK]] or a trigger, before it sends the
next. `%walkconfirm` shows whether the step has been confirmed.

## Parameters

| Parameter | Description |
|---|---|
| `value` | Optional. `1` marks the step as confirmed and `0` as not confirmed. Without it the function only reads. |

## Details

- Returns `1` when the current step is confirmed and `0` when it is still waiting. It starts as `1`.
- Setting the flag does not send anything. It only changes what a script sees, so use [[#OK]] to carry on the walk.
- It is meaningful in slow walk mode (see [[%walkmode]]).

## Examples

```
#IF (%walkconfirm() = 0) {#SHOW Waiting for the step to be confirmed}
```
Reports a step that is still waiting.

## Differences from cMUD

- None.
