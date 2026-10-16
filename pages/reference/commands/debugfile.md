---
summary: "Records everything sent to and from the MUD into files, to find protocol problems."
syntax:
  - "#DEBUGFILE raw-file readable-file"
  - "#DEBUGFILE"
categories: [Debugger, Protocols]
related: ["#DEBUG", "#READ", "#SENDSB"]
---

`#DEBUGFILE` logs the raw conversation with the MUD. It is for chasing telnet and colour-code problems, and for sending a
capture to someone who can read it.

## Parameters

| Parameter | Description |
|---|---|
| `raw-file` | An exact copy of the incoming data, control codes included. |
| `readable-file` | A readable packet trace of data both ways, with control codes written as `<IAC>`, `<SB>`, `<ESC>` and so on. |

## Details

- With no arguments, logging stops.
- Both files must be inside the data directory. They are replaced when logging starts.
- `#READ testraw.txt raw` plays a raw file back through the client as if the MUD had sent it.

## Examples

```
#DEBUGFILE testraw.txt test.txt
```
Starts logging.

```
#DEBUGFILE
```
Stops logging.
