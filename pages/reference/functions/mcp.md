---
summary: Returns the values of an MCP message the MUD sent.
syntax:
  - "%mcp(message)"
categories: [Protocols]
related: ["%gmcp", "%mxp"]
---

MCP (MUD Client Protocol) lets a MUD send structured messages. `%mcp` returns the latest values sent with a message
name as a record.

## Parameters

| Parameter | Description |
|---|---|
| `message` | The name of the MCP message, for example `dns-mud-moo-org-simpleedit-content`. |

## Details

- Returns a record of the message's keys and values. The record is empty when the MUD has sent no such message.

## Examples

```
#SHOWDB %mcp("dns-mud-moo-org-simpleedit-content")
```
Shows what the MUD last sent with that message.
