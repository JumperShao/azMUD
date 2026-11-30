---
summary: Returns the character for a character code, or a special character as currently set.
syntax:
  - "%char(code)"
  - "%char(special)"
categories: [Conversion, String]
related: ["%ascii", "%hexstr", "#SEND"]
---

`%char` turns a number into the character it stands for, which is how you put characters such as a line feed into text.

## Parameters

| Parameter | Description |
|---|---|
| `code` | The character code (Unicode), a number from 1 to 65535. |
| `special` | One of the special characters of zScript: `#` `;` `:` `@` `%` `!` `.` `>` `&` `/`. Any other text gives its first character. |

## Details

- With a number, returns the character with that code. Returns an empty string for 0, for negative numbers and for
  numbers beyond 65535.
- With a special character, returns the character that now plays that role. If you changed the command character from
  `#` to `/` in the special characters preferences, `%char(#)` returns `/`. A special character you have not changed
  returns itself. This lets scripts work whatever the user has set.
- The ten are the command (`#`), separator (`;`), focus (`:`), variable (`@`), parameter (`%`), history (`!`), speedwalk
  (`.`), map direction (`>`), database (`&`) and class (`/`) characters, as in cMUD. Text that is neither a number nor
  one of these gives its first character (`%char(x)` is `x`).
- `%char` without parentheses is a different thing: the predefined variable that holds the name of the character you
  are playing.

## Examples

```
#SENDRAW %char(10)
```
Sends a line feed.

```
#SHOW %char(65)%char(66)
```
Shows `AB`.

```
#SHOW The command character is %char(#)
```
Shows the character that starts commands in this profile.

## Differences from cMUD

None known (checked against the cMUD source).
