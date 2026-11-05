# Macros and keys

A macro runs commands when you press a key. Put `cast 'heal'` on ++f1++, or `flee` on ++alt+f++, and one keypress does it.
The numeric keypad can also walk for you.

## Make a macro

The quickest way: **Actions › Define Macro Key…**. Press the key, and the dialog says whether it already has a macro and
shows its command. Type the command and choose **Save**, or **Cancel**. **Open in Package Editor** saves it and shows it
with all its options.

In the [package editor](package-editor.md), choose **New ▾ › Macro**. Click the **Key** box and press the key combination
(the box says "click, then press a key…"), then write the commands in **Script Text**.

![A macro in the package editor](../images/shots/editor-macro.png){ .shot }

*A macro on a key, with its Send, Append and Daisy chain options.*

From a script, use [[#KEY]]:

```
#KEY F1 {cast 'heal' self}
#KEY ALT-D {drink water}
```

[[#UNKEY]] removes a key. `#KEY` with no arguments lists the keys you have.

## Key names

A key is named in capitals, with its modifiers in front: `F1`, `CTRL-A`, `ALT-F2`, `SHIFT-CTRL-UP`, `META-X`. The modifiers
are `CTRL`, `ALT` (or `OPTION`), `SHIFT` and `META` (or `CMD`). Angle
brackets are accepted (`<F1>`) and case does not matter. The keypad is `KEY_PAD0` to `KEY_PAD9`, `KEY_PAD+`, `KEY_PAD-`,
`KEY_PAD*`, `KEY_PAD/` and `KEY_PAD.`. Macros imported from cMUD name the keypad `KEY8`, `ADD`, `SUB`, `MUL`, `DIV` and
`DEC`; they match the same keys.

On a Mac, ++ctrl++ is cMUD's Ctrl key and ++cmd++ is left for the menus, so a macro on `CTRL-A` is the Control key, not
Command.

!!! note "Keys that type text"
    A macro on a letter, digit, punctuation or ++space++ is ignored by default, so typing is never swallowed. Turn on the
    **Allow any key to be a macro** preference (`AnyMacro`) if you want macros on those keys.

## What a macro does when you press it

Three options control it.

| Option | Script option | Effect |
|---|---|---|
| **Send (execute the commands)** | on unless `nosend` | Runs the commands. |
| **Append to the command line** | `append` | Adds the text to the end of the command line. With **Send** off (`append\|nosend`) the text waits there for you to finish and send it. |
| **Daisy chain** | `chain` | If the command line ends with a space, adds the text and sends the whole line. Otherwise the key runs as normal. |

Daisy chaining builds commands from several keys. Put `go ` (with a trailing space) on ++f5++ as an appending key
that does not send, and `north` on `KEY_PAD8` and `south` on `KEY_PAD2` with **Daisy chain**:

```
#KEY F5 {go } {} {append|nosend}
#KEY KEY_PAD8 {north} {} {chain}
#KEY KEY_PAD2 {south} {} {chain}
```

Press ++f5++, then the keypad 8: `go north` is sent.

The script of a macro is ordinary zScript, so it can hold several commands, call aliases and set variables:

```
#KEY F2 {#IF (@hp < 50) {quaff potion} {cast 'cure'}}
#KEY F9 {#CLASS combat 1;#SHOW Combat scripts on}
```

## Keypad navigation

With keypad navigation on ("The numeric keypad walks" in **Preferences › Session › Keyboard**, on by default), the
numeric keypad walks:

| Key | Command | Key | Command |
|---|---|---|---|
| <kbd>Num 8</kbd> | north | <kbd>Num 2</kbd> | south |
| <kbd>Num 4</kbd> | west | <kbd>Num 6</kbd> | east |
| <kbd>Num 7</kbd> | northwest | <kbd>Num 9</kbd> | northeast |
| <kbd>Num 1</kbd> | southwest | <kbd>Num 3</kbd> | southeast |
| ++num-minus++ | up | ++num-plus++ | down |
| <kbd>Num 5</kbd> | look | | |

The directions go through the command line exactly as if you had typed them, so aliases still apply and the
[mapper](../mapper/index.md) follows your moves. A macro on the same key takes over from navigation, so you can change what
any of these keys does with `#KEY KEY_PAD5 {score}`.

When you draw a map, the keypad can build it too: **Zone › Keyboard Creation** in the map panel uses the same keys to make
linked rooms. See
the [mapper guide](../mapper/index.md).

## Special keys

- ++esc++ clears the command line and stops running scripts (loops, waits, dialogs).
- ++ctrl+r++ switches parsing on and off.
- ++f1++ opens the help at the word under the caret, unless you gave ++f1++ a macro.
- In the package editor, keys are the editor's own while the keyboard is in it. The session's macros do not run there.

## When a key does nothing

- Check that the macro and its class are enabled.
- Check that the key name is right: **Actions › Define Macro Key…** shows how azMUD names the key you press.
- The key may be one of the menus' shortcuts. On a Mac a plain ++cmd++ key is always a menu shortcut.
- In character mode (**Preferences › Session › Keyboard**) ++ctrl++ keys go to the MUD as control codes when the
  preference **Enable Macros in Character Mode** (`CharMacros`) is off. It is on by default, so a macro on a ++ctrl++ key
  runs instead.
