---
summary: "Removes a package from the current session."
syntax:
  - "#UNLOAD name"
categories: [Session, Settings]
related: ["#LOAD", "#KILLALL"]
---

`#UNLOAD` takes a package that was added with [[#LOAD]] out of memory. Its settings stop working for this session.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The name of the package. |

## Details

- A warning says so when the package is not loaded.

## Examples

```
#UNLOAD "English Keypad"
```
Unloads the package called `English Keypad`.
