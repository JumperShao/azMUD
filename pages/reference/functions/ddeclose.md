---
summary: Would close a DDE connection. Not available in azMUD.
syntax:
  - "%ddeclose"
categories: [Misc]
related: ["%ddeopen", "%dde", "%ddemacro", "%ddepoke", "#DDE"]
---

`%ddeclose` is cMUD's way to close the connection that `%ddeopen` opened to another Windows program through DDE (Dynamic Data Exchange). azMUD runs on Windows, macOS and Linux, and DDE exists only on Windows, so this function is not supported on any of
them.

Calling it shows a warning once, saying that it is not supported on this platform, and returns an empty value.

## Differences from cMUD

- Dropped: azMUD cannot exchange data with other programs through DDE, and other programs cannot send it commands that way.
