---
summary: "Sends the session's character name to the MUD."
syntax:
  - "#CHARACTER"
categories: [Session]
related: ["#CONNECT", "#TRIGGER"]
---

`#CHARACTER` types your character's name, as set in the session settings, as a command. Use it to log in from a
trigger on the MUD's name prompt.

## Details

- It sends an empty line if the session has no character name.
- The name is kept in the session settings, not in the package.

## Examples

```
#TRIGGER {^Username:} {#CHARACTER}
```
Answers the login prompt with the character name.
