---
summary: Returns or sets whether a window hides itself until it is needed.
syntax:
  - "%autohide(window [, state])"
categories: [Windows]
related: ["#WINDOW", "%window"]
---

`%autohide` reads or sets the auto-hide state of a window.

## Parameters

| Parameter | Description |
|---|---|
| `window` | The window's name. |
| `state` | Optional. `1` shows the window, `0` hides it, `-1` shows it for a few seconds and then lets it hide again. |

## Details

- Returns the state that is in force for the window: 1 or 0.
- A window that has never been given a state reports 1.
- `-1` is a temporary peek and is not remembered; `0` and `1` are.

## Examples

```
#SHOW %autohide(Chat)
```
Shows the state of the window called `Chat`.

```
#CALL %autohide(Chat,-1)
```
Shows the window for a few seconds, for instance when a message arrives for it.
