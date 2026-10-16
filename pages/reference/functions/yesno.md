---
summary: Shows a question with buttons and returns the button you pressed, 1 or 0 for two buttons.
syntax:
  - "%yesno(message [, button1 [, button2 ...]])"
categories: [Windows, Misc]
related: ["#YESNO", "%pick", "%prompt", "#CASE", "#IF"]
---

`%yesno` opens a small dialog with a question and waits for your answer. Because it returns a value, you can use it inside
a condition or an expression. [[#YESNO]] has more options and runs commands for each button.

## Parameters

| Parameter | Description |
|---|---|
| `message` | The question to show. |
| `button1`, `button2`, ... | Optional. The buttons. Without any, the dialog has Yes and No. Write `Caption:Value` to show a caption other than the value, and put `*` before a button to make it the default. |

## Details

- With two buttons, the result is `1` for the first (Yes) and `0` for the second (No).
- With more than two buttons, the result is the number of the button, counting from 1, which suits [[#CASE]].
- Closing the dialog with Escape gives `0`.
- The script waits for the answer when the call is in a statement such as `#IF` or `#SAY`. Where a script cannot wait
  for a dialog, a warning is shown and the answer is `0`.
- A script run without a user interface shows a warning and returns an empty value.
- Because the answer is a value, local variables work in the branches: `#IF (%yesno("Go?")) {$tmp = 1} {$tmp = 2}`.

## Examples

```
#IF (%yesno("Do you really want to quit now?")) {quit}
```
Quits only after you press Yes.

```
#CASE %yesno("Which way?", "North", "South", "Stay") {n} {s} {#SHOW Staying}
```
Shows three buttons and runs the command of the one you press.

## Differences from cMUD

- With no buttons given, aMUD shows Yes and No. cMUD's help says Yes, No and Cancel.
