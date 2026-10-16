---
summary: "Assigns commands to a key, such as F1 or Ctrl-A, or lists your keys."
syntax:
  - "#KEY [key {commands} [class [options]]]"
categories: [Settings, Triggers and events]
related: ["#UNKEY", "#ALIAS", "#BUTTON", "#INPUT", "#CLASS"]
---

A macro key runs commands when you press a key. `#KEY` creates one, or changes the key's commands if it already exists.
With no arguments, it lists the keys you have defined.

## Parameters

| Parameter | Description |
|---|---|
| `key` | The key's full name: `F1`, `CTRL-A`, `ALT-F2`. Angle brackets around it (`<F1>`) are allowed, and the case does not matter. |
| `commands` | The commands to run when the key is pressed. |
| `class` | Optional. The class to put the key in. Empty means the current class. |
| `options` | Optional. A list of options separated by `\|`. |

The options are:

| Option | Effect |
|---|---|
| `append` | Appends the key's text to the command line. |
| `nosend` | Does not send the text to the MUD. |
| `chain` | Chains keys: if the command line ends with a space, the key's text is added to it and the whole line is sent. Otherwise the key is sent as normal. |

## Details

- Normally pressing the key sends the commands and leaves the command line untouched.
- Defining a key that already exists in the class replaces its commands and options. Remove one with [[#UNKEY]].

## Examples

```
#KEY F1 {eat bread}
```
F1 sends `eat bread`.

```
#KEY F1 {eat bread} {} {append|nosend}
```
F1 appends `eat bread` to the command line and does not send it, so you can add to it.

```
#KEY ALT-D {drink water}
```
Alt-D sends `drink water`.
