---
summary: "Not available: DDE is a Windows-only way for programs to talk to each other."
syntax:
  - "#DDE server topic macro"
categories: [Other languages]
related: ["#CMD", "#LAUNCH"]
---

In cMUD, `#DDE` sent a command to another running program through Windows Dynamic Data Exchange. DDE exists only on
Windows, so azMUD does not support it. The command is accepted so imported scripts load, but it does nothing; a
message says it is not supported.

## Details

- The `%dde` functions are not available either.
- To start another program, use [[#LAUNCH]]. To open a web page, use [[#URL]].

## Examples

```
#URL http://www.zuggsoft.com/cmud
```
Opens a web page, which `#DDE FIREFOX WWW_OpenURL` did in cMUD.

## Differences from cMUD

- Not available. cMUD was also a DDE server (`#DDE CMUD CMUD "..."` ran commands from other programs); azMUD is not.
