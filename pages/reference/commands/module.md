---
summary: "Makes a module, or switches to one, so that new settings go into it."
syntax:
  - "#MODULE [name [enabled]]"
categories: [Settings, Session]
related: ["#CLASS", "#LOAD", "#KILLALL"]
---

A module is a top-level class that groups settings, such as everything for one area or one package. When a module is
current, aliases, triggers and other settings you make go into it.

## Parameters

| Parameter | Description |
|---|---|
| `name` | Optional. The module to make or switch to. It is created if it does not exist. `0` or an empty name goes back to the session's own window. |
| `enabled` | Optional. `0` disables the module, and any other value enables it. The current module does not change when you give this. |

With no arguments, the known modules are listed and the current one is marked.

## Examples

```
#MODULE Combat
```
Makes the `Combat` module and makes it current.

```
#MODULE Combat 0
```
Disables the module.

```
#MODULE 0
```
Goes back to the session's own settings.
