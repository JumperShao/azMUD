---
summary: "Adds a word to the tab-completion list, or lists the words."
syntax:
  - "#TAB"
  - "#TAB word [value] [class]"
categories: [Settings, User interface]
related: ["#UNTAB", "#CLASS"]
---

Tab completion finishes a word you have started typing in the command line. `#TAB` adds your own words to the list, such as
the names of friends, mobs or spells that do not appear in the MUD's text.

## Parameters

| Parameter | Description |
|---|---|
| `word` | The word to add. Without it, the tab words are listed. |
| `value` | Optional. Text to put on the command line instead of the word, when the whole word has been typed and you press Tab. |
| `class` | Optional. The class to create the word in. |

## Details

- Adding a word that exists already changes its value.
- [[#UNTAB]] removes a word.

## Examples

```
#TAB zugg
```
Adds `zugg` to the list.

```
#TAB k "kill orc"
```
Typing `k` and pressing Tab puts `kill orc` on the command line.

```
#TAB
```
Lists the tab words.
