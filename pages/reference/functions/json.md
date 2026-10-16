---
summary: Converts a list or record to JSON text, or JSON text to a list or record.
syntax:
  - "%json(value)"
  - "%json(text)"
categories: [Conversion, Records, Lists]
related: ["%list", "%expanddb", "%expandlist"]
---

`%json` goes both ways. Given a list or record, it returns JSON text. Given JSON text, it builds the list or record
that the text describes. Use it to read data that a MUD sends as JSON, such as GMCP, or to pass your data to another
program.

## Parameters

| Parameter | Description |
|---|---|
| `value` | A list or record, usually a variable (`@Char`). The name of a variable without `@` (`Char`) works too. |
| `text` | JSON text: an object `{...}` or an array `[...]`. |

## Details

- A record becomes a JSON object and a list a JSON array, nested lists and records included. Numbers stay numbers;
  everything else becomes a quoted string. Quotes and characters such as `<` inside a string are written as `"`
  and `<`.
- Text in list form (`a|b|c`) or record form (`Level=20|Name=Zugg`) counts as a list or record:
  `%json("a|b|c")` is `["a","b","c"]`.
- Valid JSON text that starts with `{` or `[` becomes a record or a list. Objects become records and arrays become
  lists, at every level.
- Anything else is returned as a JSON string or number: `%json(hello)` is `"hello"` and `%json(42)` is `42`. Text
  that starts with `{` but is not valid JSON is returned as a JSON string too.
- When you write JSON in a quoted string, double the quotes: `%json("{""Level"":20}")`.

## Examples

```
#VAR Char {Level=20|Name=Zugg}
#SHOW %json(@Char)
```
Shows `{"Level":20,"Name":"Zugg"}`.

```
db = %json("{""Level"":20,""Name"":""Zugg""}")
#SHOW @db.Name
```
Builds a record from JSON text and shows `Zugg`.

```
#VAR list {a|b|c}
#SHOW %json(@list)
```
Shows `["a","b","c"]`.
