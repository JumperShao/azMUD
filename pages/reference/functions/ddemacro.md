---
summary: Would send a macro to a DDE server. Not available in azMUD.
syntax:
  - "%ddemacro([server, topic, macro])"
categories: [Misc]
related: ["%ddeopen", "%ddeclose", "%dde", "%ddepoke", "#DDE"]
---

`%ddemacro` is cMUD's way to tell another Windows program to run a macro, through DDE (Dynamic Data Exchange), an old Windows inter-process protocol. azMUD runs on Windows, macOS and Linux, and DDE exists only on Windows, so this function is not supported on any of
them.

Calling it shows a warning once, saying that it is not supported on this platform, and returns an empty value.

## Differences from cMUD

- Dropped: azMUD cannot exchange data with other programs through DDE, and other programs cannot send it commands that way.
