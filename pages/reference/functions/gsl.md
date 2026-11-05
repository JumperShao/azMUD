---
summary: Not available in azMUD (Simutronics GSL codes).
syntax:
  - "%gsl(character)"
categories: [Protocols]
related: []
---

In cMUD, `%gsl(X)` returned the last value a Simutronics game had assigned to a GSL code letter, for example the current
hit points.

azMUD does not support it. GSL is a retired protocol that Simutronics never documented, and current Simutronics games
use an XML protocol instead, so no client can decode it. Calling the function does nothing useful.

## Differences from cMUD

- Dropped: azMUD does not read Simutronics GSL codes. Use the game's XML protocol data instead.
