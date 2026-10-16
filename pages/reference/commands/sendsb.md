---
summary: "Sends a telnet subnegotiation to the MUD."
syntax:
  - "#SENDSB number text"
categories: [Protocols]
related: ["#SENDGMCP", "#SENDRAW", "#TRIGGER"]
---

Telnet subnegotiations carry the data of telnet options, such as terminal type, window size or MUD-specific options
(MSDP, ATCP, option 200). `#SENDSB` sends one: `IAC SB number text IAC SE`.

## Parameters

| Parameter | Description |
|---|---|
| `number` | The telnet option number, from 0 to 255. Anything else is an error. |
| `text` | The data. It is not echoed or processed. Several arguments are joined with spaces. |

## Details

- Nothing is sent when you are not connected, and a warning is shown.
- Send to the MUD from a telnet trigger to reply to its subnegotiation.

## Examples

```
#SENDSB 200 "test"
```
Sends `IAC SB 200 test IAC SE`.

## Differences from cMUD

None.
