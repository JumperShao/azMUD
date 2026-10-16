---
summary: "Asks a yes/no question in a dialog and runs the commands for the answer."
syntax:
  - "#YESNO question {yes-commands} [{no-commands}]"
  - "#YESNO question {caption:commands} {caption:commands} ..."
categories: [User interface, Control]
related: ["%yesno", "#PROMPT", "#PICK", "#IF"]
---

`#YESNO` stops the script, shows a dialog with the question and runs the commands of the button you press.

## Parameters

| Parameter | Description |
|---|---|
| `question` | The text shown in the dialog. |
| `{yes-commands}` | Run when you press Yes. |
| `{no-commands}` | Optional. Run when you press No. |
| `{caption:commands}` | Instead of Yes and No, give each button a caption and the commands it runs. You can have more than two. A `*` before a caption makes it the default button. |

## Details

- Pressing Escape closes the dialog and runs nothing.
- Local variables (`$name`) cannot be used in the command blocks, because the commands run after the dialog closes. Use
  [[%yesno]] with [[#IF]] to keep locals: `#IF (%yesno("Sure?")) {$x = 1} {$x = 2}`.
- Without a user interface, the command warns and does nothing.

## Examples

```
#YESNO "Do you want to sac the corpse?" {sac corpse}
```
Sacrifices the corpse only if you answer Yes.

```
#YESNO "Where do you want to go?" {Temple:.temple} {Guild:.guild} {*Web:#URL https://example.com}
```
A dialog with three buttons; the third is the default.
