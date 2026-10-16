---
summary: Returns a random whole number, between 0 and 99 or between limits you give.
syntax:
  - "%random"
  - "%random(max)"
  - "%random(min, max)"
categories: [Math, Dice]
related: ["%dice", "%case", "%item", "%numitems"]
---

`%random` returns a random integer. Use it to vary what a script does, or to pick an item of a list.

## Parameters

| Parameter | Description |
|---|---|
| `min` | Optional. The lowest number that can be returned. With only one argument, that argument is `max` and the lowest number is 0. |
| `max` | Optional. The highest number that can be returned. Without any argument, the range is 0 to 99. |

## Details

- Returns a whole number from `min` to `max`, both included.
- With no arguments, returns a number from 0 to 99.
- When `max` is lower than `min`, the two are swapped: `%random(5, 2)` is 2 to 5.
- `%random(0)` is always 0. Arguments that are not numbers count as 0.

## Examples

```
#SHOW %random(1, 6)
```
Shows a number from 1 to 6, as a die roll.

```
#SHOW %item(@dirList, %random(1, %numitems(@dirList)))
```
Picks an item of the list `dirList` at random.

```
#LOOP 3 {#ADD sum %random(1, 20)}
```
Adds three random numbers from 1 to 20 to the variable `sum`.
