---
summary: "Puts text on the command line without sending it."
syntax:
  - "#INPUT text [select]"
categories: [User interface, Display]
related: ["#SEND", "#H-"]
---

`#INPUT` replaces what is on the command line with `text`. You can then edit it and press Enter. Use it from a key or
a button to start a command that needs a name or a number typed after it.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text to put on the command line. Variables and functions in it are expanded. |
| `select` | Optional. A non-zero value selects the text, so typing replaces it. |

## Examples

```
#INPUT {get @item}
```
Puts `get ` and the value of `item` on the command line.

```
#KEY F7 {#INPUT {kill } 1}
```
Pressing F7 starts a kill command.
