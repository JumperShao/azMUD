---
summary: "Cancels a gag on the current line."
syntax:
  - "#UNGAG"
categories: [Display, Triggers and events]
related: ["#GAG", "#GAGON", "#GAGOFF", "#SUBSTITUTE"]
---

`#UNGAG` is used in a trigger to show a line that an earlier trigger hid with [[#GAG]].

## Examples

```
#TRIGGER {Zugg} {#GAG}
#TRIGGER {tells you} {#UNGAG}
```
Lines with `Zugg` are hidden, except those that also contain `tells you`.
