---
summary: "Asks you for a value in a dialog and stores it in a variable."
syntax:
  - "#PROMPT varname [caption [echochar]]"
categories: [User interface, Variables]
related: ["#PICK", "#YESNO", "#VARIABLE"]
---

`#PROMPT` shows a small dialog that asks for text and stores the answer in a variable. The script waits until you answer.

## Parameters

| Parameter | Description |
|---|---|
| `varname` | The variable to set. Write the name without `@`. The variable's current value is the suggestion shown in the dialog. |
| `caption` | Optional. The question to show. Without it the dialog says `Enter a value for varname`. |
| `echochar` | Optional. When given, what you type is hidden, as for a password. Any value will do, `*` by convention. |

## Details

- If you cancel the dialog, the variable keeps its old value.
- Needs a window to show the dialog. Without one a warning is shown and nothing happens.
- Do not use `#PROMPT` inside a [[#SECTION]]: the section stays locked while the dialog is open.

## Examples

```
#PROMPT tank
```
Asks `Enter a value for tank` and stores the answer in `@tank`.

```
#PROMPT tank "Enter the name of the tank"
```
The same with your own question.

```
#PROMPT password "Enter a password" "*"
```
The typing is hidden.

## Differences from cMUD

None.
