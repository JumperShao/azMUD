---
summary: "Removes a key from a record variable."
syntax:
  - "#DELKEY varname key"
categories: [Records, Removing settings]
related: ["#ADDKEY", "#DBDELETE"]
---

`#DELKEY` removes a key and its value from a record variable, the opposite of [[#ADDKEY]].

## Parameters

| Parameter | Description |
|---|---|
| `varname` | The record variable, without the `@`. |
| `key` | The key to remove. A list of keys removes all of them. |

## Examples

```
#DELKEY db Name
```
Removes the key `Name` from the record `db`.

```
#DELKEY db {Name|Level}
```
Removes both keys. A key that is not in the record is ignored.
