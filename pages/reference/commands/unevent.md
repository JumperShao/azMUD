---
summary: "Deletes an event handler."
syntax:
  - "#UNEVENT id"
categories: [Removing settings, Triggers and events]
related: ["#EVENT", "#RAISEEVENT"]
---

`#UNEVENT` removes the handlers you set with [[#EVENT]].

## Parameters

| Parameter | Description |
|---|---|
| `id` | The id of a handler or the name of the event. Every handler that matches is removed. |

## Examples

```
#UNEVENT onConnect
```
Removes the handlers of the `onConnect` event.
