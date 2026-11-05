---
summary: "Tells the MUD that your client supports Pueblo."
syntax:
  - "#PUEBLO"
categories: [Protocols]
related: ["#SENDRAW", "#SENDSB"]
---

Pueblo is an old protocol that lets a MUD send formatted text and links. A Pueblo MUD announces itself with a line such as
`This world is Pueblo 2.50 enhanced`, and expects the client to answer. azMUD answers on its own when it sees that line,
so you rarely need `#PUEBLO`. Run it yourself for a MUD that does not announce itself.

## Details

- It sends `PUEBLOCLIENT 2.01 md5="..."` to the MUD and turns on Pueblo handling for the session.
- If Pueblo is switched off in the session's options, the reply is still sent but the handling is not turned on.

## Examples

```
#PUEBLO
```
Answers the MUD as a Pueblo client.

## Differences from cMUD

None.
