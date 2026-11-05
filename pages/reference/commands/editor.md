---
summary: "Opens the settings editor on a setting."
syntax:
  - "#EDITOR name [kind]"
categories: [User interface]
related: ["#CMD", "#ALIAS", "#CLASS"]
---

`#EDITOR` opens the editor for one setting, an alias, trigger, class, variable and so on, as if you had picked it in the
settings list.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The setting's name or id. Classes are looked for first. |
| `kind` | Optional. `alias`, `trigger`, `class`, `variable`, `macro`, `path` and so on, to choose between settings with the same name. |

## Details

- If no such setting exists, a warning is shown.
- It needs azMUD's window.

## Examples

```
#ALIAS test {hello}
#EDITOR test
```
Creates an alias and opens it in the editor.
