---
summary: "Replaces the text a trigger matched with other text, or creates a trigger that does so."
syntax:
  - "#SUBSTITUTE text"
  - "#SUBSTITUTE pattern text"
categories: [Display, Triggers and events]
related: ["#PSUB", "#GAG", "#COLOR", "#CW", "#TRIGGER", "%line"]
---

`#SUBSTITUTE` changes what appears in your output window. Inside a trigger it swaps the matched text for new text. With
two arguments it creates that trigger for you.

## Parameters

| Parameter | Description |
|---|---|
| `pattern` | Optional. A trigger pattern. When given, `#SUBSTITUTE` creates a trigger for it instead of acting on the current line. |
| `text` | The replacement text. It can use `%1` to `%99` for the parts of the pattern in parentheses, and functions; both are worked out each time the trigger fires. It may contain ANSI colour codes and MXP tags (`<send>`, `<a>`), which become colours and links. |

## Details

- In a trigger script, only the text the trigger matched is replaced. The rest of the line stays.
- With two arguments, `#SUBSTITUTE Zugg CMUD-Guru` is the same as `#TRIGGER {Zugg} {#SUBSTITUTE CMUD-Guru}`.
- Triggers tested after this one still match the line as it was received (cMUD: substituted text is not processed by further triggers); what they colour or replace lands in the right place in the new text.
- Outside a trigger there is no line to change, and the one-argument form does nothing (cMUD documents `#SUBSTITUTE` for triggers only).
- [[#PSUB]] replaces a part of the line by position instead.

## Examples

```
#TRIGGER {(*) tells you,} {#SUBSTITUTE {%1:}}
```
Shows `Bob tells you,` as `Bob:`.

```
#SUBSTITUTE Zugg CMUD-Guru
```
Every `Zugg` in the output is shown as `CMUD-Guru`.

```
#SUBSTITUTE {lt(%w)} {%lower(%1)}
```
Shows the word after `lt` in lower case.
