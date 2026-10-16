---
summary: "Sends your character's password to the MUD without showing it."
syntax:
  - "#PW"
categories: [Session]
related: ["#CHARACTER", "#SEND", "#SENDRAW"]
---

`#PW` sends the password saved with the session, followed by a new line. The password is not echoed on your screen.

## Details

- The password comes from the session's settings, so scripts never need to contain it.
- If the session has no password, an empty line is sent.

## Examples

```
#TRIGGER {^Password:} {#PW}
```
Answers the MUD's password prompt.

## Differences from cMUD

None.
