---
summary: Asks you to type a value in a dialog and returns what you typed.
syntax:
  - "%prompt([default [, message [, echochar]]])"
categories: [Windows, Misc]
related: ["#PROMPT", "%pick", "%yesno", "#SEND"]
---

`%prompt` opens a small dialog with an input box. What you type is the result, so scripts can ask you for a number,
a name or a password.

## Parameters

| Parameter | Description |
|---|---|
| `default` | Optional. The text first shown in the box. |
| `message` | Optional. The question shown above the box. Without it, `Enter a value` is shown. |
| `echochar` | Optional. When it is given, what you type is hidden (a password box). |

## Details

- Returns the text you typed. Returns an empty string when you cancel.
- The function waits for your answer. Use it in a statement (`#VAR amount %prompt(...)`, `#SEND %prompt(...)`); in
  other places it cannot wait, and says so in a warning.
- A client without a user interface warns and returns nothing.

## Examples

```
#VAR amount %prompt(500, "How many to sell?")
```
Asks how many to sell, suggesting 500.

```
#SEND %prompt("", "Enter password", "*")
```
Asks for a password with the typing hidden and sends it.
