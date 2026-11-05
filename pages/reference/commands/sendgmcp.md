---
summary: "Sends a GMCP message to the MUD."
syntax:
  - "#SENDGMCP Module.Message [data]"
categories: [Protocols]
related: ["#SENDSB", "#SENDRAW", "#TRIGGER"]
---

GMCP is the out-of-band channel many MUDs use to send data such as your hit points, the room you are in or your
inventory, and to take requests. `#SENDGMCP` sends one message to the MUD, for example a request for your inventory.
Use a GMCP trigger to react to what comes back.

## Parameters

| Parameter | Description |
|---|---|
| `Module.Message` | The name of the GMCP package, which may have sub-modules: `Char.Items.Inv`. |
| `data` | Optional. The data to send, which azMUD turns into JSON: a record such as `{group=elemancy|name=firelash}` becomes a JSON object, a list a JSON array, and a number a number. Text that already is JSON is sent as it is. Anything else is sent as a JSON string. |

## Details

- Without `data` only the package name is sent.
- `#GMCP` is another name for the same command.

## Examples

```
#SENDGMCP Char.Items.Inv
```
Asks the MUD for your inventory.

```
#SENDGMCP Char.Skills.Get {group=elemancy|name=firelash}
```
Sends the request with a JSON object that has the keys `group` and `name`.

```
#SENDGMCP "core.supports.set" $list
```
Sends a list held in a variable as a JSON array.

## Differences from cMUD

None.
