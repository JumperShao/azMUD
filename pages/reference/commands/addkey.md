---
summary: "Sets one or more keys in a record variable."
syntax:
  - "#ADDKEY varname key value"
  - "#ADDKEY varname {key=value|key=value...}"
categories: [Records, Variables]
related: ["#DELKEY", "#DBPUT", "%additem"]
---

A record variable holds `key=value` pairs. `#ADDKEY` adds a key to it, or changes the value of a key that is already
there.

## Parameters

| Parameter | Description |
|---|---|
| `varname` | The record variable, without the `@`. It is created if it does not exist. |
| `key` | The key to set. A list of keys in braces, `{Name\|Level}`, sets all of them to the same `value`. |
| `value` | The value. It can itself be a list or a record, which gives nested structures. Words after the value are part of it: `#ADDKEY db Name Zugg the Great` sets `Name` to `Zugg the Great`. |

## Details

- With only two arguments, the second is a whole set of pairs: `#ADDKEY db {Name=Zugg|Level=20}`.
- A key that is already in the record gets the new value.
- Read a key back with `@db.Name`.

## Examples

```
#ADDKEY db Name Zugg
```
Sets the key `Name` of the record `db` to `Zugg`.

```
#ADDKEY db {Name=Zugg|Level=20}
```
Sets two keys at once.

```
#ADDKEY db {Name|Level} ""
```
Sets both keys to empty.

```
#ADDKEY db list @list;#SHOW @db.list.2
```
Stores a list inside the record and reads its second item.

## Differences from cMUD

- Keys stay in the order they were added: after `#ADDKEY t name Zugg;#ADDKEY t level 20`, `@t` is `name=Zugg|level=20`. cMUD 3.34 keeps a table's keys in its internal hash order, so there `@t` is `level=20|name=Zugg`, and [[#LOOPDB]] and [[%iskey]] follow that order. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **Tables keep their keys in hash order** (`CmudTableOrder`) on, and in a package that runs as cMUD.
