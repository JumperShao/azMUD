---
summary: "Runs commands once for each item of a list, with the item in %i."
syntax:
  - "#FORALL list {commands}"
categories: [Loops, Lists]
related: ["#LOOP", "#LOOPDB", "#LOOPVIEW", "#BREAK", "#CONTINUE", "%i"]
---

`#FORALL` goes through a list and runs the commands for each item. The current item is in [[%i]].

## Parameters

| Parameter | Description |
|---|---|
| `list` | The items, separated by `\|`. This is usually a variable such as `@list`; write `@list`, not just the name. An empty list runs nothing. |
| `commands` | The commands to run for each item. |

## Details

- Use [[#BREAK]] to leave the loop early and [[#CONTINUE]] to go to the next item.
- When the items are records (from a JSON list or GMCP, for example), `%i.name` reads the `name` field of the current
  item.
- When the items are database records (the result of [[%find]] or [[%query]]), each record becomes the current record in
  turn, so you can read its fields with `&Field`.
- `{%i}` on its own does not run an item such as `#SAY hello` as a command. To run each item as a command, use
  `{#EXEC %i}`.

## Examples

```
list="sword|ring|shield"
#FORALL @list {repair %i}
```
Sends `repair sword`, `repair ring` and `repair shield`.

```
#FORALL {north|east} {#EXEC %i}
```
Runs each item as a command.

```
#FORALL %find(Blue,Potions) {#SHOW &Name}
```
Shows the `Name` of each blue potion in the `Potions` view.
