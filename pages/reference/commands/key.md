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
| `key` | The key's full name: `F1`, `CTRL-A`, `ALT-F2`, `SHIFT-CTRL-UP`. The modifiers are `CTRL`, `ALT` (or `OPTION`), `SHIFT` and `META` (or `CMD`), in any order. Keypad keys are `KEY_PAD8` or cMUD's `KEY8`, `ADD`, `SUB`, `MUL`, `DIV` and `DEC`. Angle brackets around the name (`<F1>`) are allowed, and the case does not matter. |
| `commands` | The commands to run when the key is pressed. |
| `class` | Optional. The class to put a new key in. Empty (`{}` or `""`) means the current class. |
| `options` | Optional. A list of options separated by `\|`. |

The options are:

| Option | Effect |
|---|---|
| `append` | Adds the key's text to the end of the command line. The commands are also run, unless you add `nosend`. |
| `nosend` | Does not run the commands. |
| `chain` | Chains keys: if the command line ends with a space, the key's text is added to it and the whole line is sent. Otherwise the key is sent as normal. |

## Details

- cMUD's other syntax, `<key>=commands`, is the same: `<ALT-D>={drink water}`.
- Normally pressing the key sends the commands and leaves the command line untouched.
- Defining a key that already exists, in any class, replaces its commands and options. Remove one with [[#UNKEY]].
- On macOS, some keys are taken by the system (Mission Control on `CTRL-UP`, for example), and `F1` to `F12` need
  the "Use F1, F2, etc. keys as standard function keys" setting or the fn key.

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

```
<ALT-D>={drink water}
```
The same key in cMUD's other syntax.
