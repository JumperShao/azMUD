---
summary: "Hides all text from the MUD until #GAGOFF turns it back on."
syntax:
  - "#GAGON"
categories: [Display]
related: ["#GAGOFF", "#GAGBLOCK", "#GAG", "#IGNORE"]
---

`#GAGON` adds one to the gag counter and stops all text from the MUD being displayed. Text is still received and
triggers still run, so you can gag the output of a command whose result a trigger reads.

Each [[#GAGOFF]] takes one off the counter, and text shows again when it reaches zero. Run `#GAGOFF 1` to reset it.

## Examples

```
#TRIGGER {^Gold: (%d)} {#VAR gold %1;#GAGOFF}
#GAGON
score
```
Hides the output of `score` until the `Gold:` line has been read.
