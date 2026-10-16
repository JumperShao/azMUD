---
summary: "Hides text from the MUD until a blank line arrives."
syntax:
  - "#GAGBLOCK"
categories: [Display, Triggers and events]
related: ["#GAG", "#GAGON", "#GAGOFF", "#GAGSPACE"]
---

`#GAGBLOCK` starts hiding the lines the MUD sends and stops at the next blank line. The blank line that ends the block is
shown. Use it in a trigger on the first line of a message that runs over several lines.

[[#GAGOFF]] ends the block early.

## Examples

```
#TRIGGER {^You are affected by:} {#GAGBLOCK}
```
Hides an affects list from its first line to the blank line after it.
