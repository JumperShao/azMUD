---
summary: Returns the text an alias expands to, with arguments filled in.
syntax:
  - "%alias(name [, argument, ...])"
categories: [Triggers, Settings]
related: ["#ALIAS", "%defined", "%param", "%params"]
---

`%alias` expands an alias without running it: you get back the alias's script text with `%1`, `%2` and so on replaced
by the arguments you give.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The name of the alias. |
| `argument` | Optional, and you can give any number. They stand in for `%1`, `%2`, ... in the alias text. |

## Details

- Returns the expanded text, or an empty string when there is no alias of that name.
- `%0` is replaced by all the arguments joined with spaces.
- Parameters that you do not supply become empty.
- Variables and functions in the text are expanded too, as cMUD does: with `#ALIAS tz {tell @who %1}` and `@who` set
  to Zugg, `%alias(tz,hi)` is `tell Zugg hi`.
- The alias is only expanded: nothing in it runs.

## Examples

```
#ALIAS bs {backstab %1 %2}
#SHOW %alias(bs)
```
Shows `backstab` followed by two spaces, because both parameters are empty.

```
#SHOW %alias(bs, cat, dagger)
```
Shows `backstab cat dagger`.

## Differences from cMUD

None known (checked in cMUD 3.34).
