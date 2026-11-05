---
summary: Would send data to a DDE server. Not available in azMUD.
syntax:
  - "%ddepoke([server, topic, item, value])"
categories: [Misc]
related: ["%ddeopen", "%ddeclose", "%dde", "%ddemacro", "#DDE"]
---

`%ddepoke` is cMUD's way to send a value to an item of another Windows program through DDE (Dynamic Data Exchange), an old Windows inter-process protocol. azMUD runs on Windows, macOS and Linux, and DDE exists only on Windows, so this function is not supported on any of
them.

Calling it shows a warning once, saying that it is not supported on this platform, and returns an empty value.

## Differences from cMUD

- Dropped: azMUD cannot exchange data with other programs through DDE, and other programs cannot send it commands that way.
