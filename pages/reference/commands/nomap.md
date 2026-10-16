---
summary: "Stops the mapper from reading a line of MUD output, or creates a trigger that does so."
syntax:
  - "#NOMAP"
  - "#NOMAP pattern"
categories: [Automapper, Triggers and events]
related: ["#TRIGGER", "#GAG", "#TAG"]
---

The mapper reads room names, descriptions and exits from the MUD's output. `#NOMAP` tells it to ignore one line, for
example a chat message that would otherwise be taken for part of a room description.

## Parameters

| Parameter | Description |
|---|---|
| `pattern` | Optional. A trigger pattern. With it, `#NOMAP` creates a trigger that ignores every line matching the pattern. Without it, `#NOMAP` applies to the line that fired the current trigger. |

## Details

- Without a pattern, use it inside the script of a trigger. Outside a trigger there is no matching line and it has
  nothing to ignore.
- The line is still displayed. Only the mapper skips it. Use [[#GAG]] to hide it as well.

## Examples

```
#TRIGGER {gossips} {#NOMAP}
```
Lines containing `gossips` are not read by the mapper.

```
#NOMAP {gossips}
```
The same thing in one command: it creates that trigger for you.

## Differences from cMUD

None.
