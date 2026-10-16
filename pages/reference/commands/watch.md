---
summary: "Adds an expression to the debugger's watch list, or lists the watched expressions."
syntax:
  - "#WATCH [expression]"
categories: [Debugger]
related: ["#UNWATCH", "#DEBUG"]
---

The watch list shows the current value of expressions while you debug a script, so you can see how variables change as it runs.

## Parameters

| Parameter | Description |
|---|---|
| `expression` | Optional. What to watch, such as `@hp` or `@hp/@maxhp`. Without it the list is shown. |

## Examples

```
#WATCH @hp
```
Adds `@hp` to the watch list.

```
#WATCH
```
Lists the watched expressions.
