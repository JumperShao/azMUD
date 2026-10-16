---
summary: Returns how many threads are running or waiting for a named section.
syntax:
  - "%section(name)"
categories: [Control, Misc]
related: ["#SECTION", "%threadid", "%threadname", "#THREAD"]
---

A section is a block of script that only one thread may run at a time (see [[#SECTION]]). `%section` tells you
whether anyone is in it, so a script can skip work, or wait, instead of running it twice at once.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The name of the section, as given to `#SECTION`. |

## Details

- Returns the lock count of the section: the number of threads that are running it or waiting to enter it.
- `0` means nobody is in the section. It is also the result for a name that no section has used.

## Examples

```
#IF (%section(Loot) = 0) {#SECTION Loot {get all corpse;#WAIT 500;sac corpse}}
```
Starts the looting only when no other thread is already doing it.

## Differences from cMUD

- None.
