---
summary: "Opens a web address in your default web browser."
syntax:
  - "#URL address"
categories: [Sounds and programs, User interface]
related: ["#LAUNCH", "#CMD"]
---

## Parameters

| Parameter | Description |
|---|---|
| `address` | The URL to open. |

## Examples

```
#URL "https://www.zuggsoft.com/"
```
Opens the page in your browser.

```
#YESNO "Open the help page?" {#URL https://example.com/help}
```
Opens it only if you answer Yes.
