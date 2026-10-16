---
summary: "Removes a key from a record variable."
syntax:
  - "#DELKEY varname key"
categories: [Records, Removing settings]
related: ["#ADDKEY", "#DBDELETE"]
---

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
