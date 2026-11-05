# Your first trigger

A trigger watches the text the MUD sends and runs commands when a line matches a pattern. In this tutorial you colour a line, then replace that trigger with one that captures a name from the line and uses it in a reply.

**You will build:** a trigger that turns tells red, and an auto-reply that thanks whoever sent them.

## What you need

- azMUD open on a connected session. The tutorial uses [Loopback Town](index.md#the-practice-world), which never sends tells by itself. You make it send one with [[#SHOW]], which shows text and runs your triggers on it as if the MUD had sent it.
- Ten minutes.

## Steps

### Colour a line

1. Click the command line and type:

    ```
    #TRIGGER {tells you} {#COLOR bold,red}
    ```

    [[#TRIGGER]] takes a pattern and the commands to run. The pattern `tells you` matches any line that contains those words. [[#COLOR]] without a pattern changes the colour of the line that fired the trigger, so the whole line turns bold red.

2. Make the MUD say something. Type:

    ```
    #SHOW {Gandalf tells you, 'Have you seen my hat?'}
    ```

    The line appears in the output in bold red.

    ![A tell coloured red](../images/shots/tut-first-trigger-red.png){ .shot }
    *The output after the `#SHOW`: the tell from Gandalf in bold red, the command line empty below it.*

### Capture a word and reply

A pattern can pick parts out of the line. Each part in parentheses becomes a number you can use in the commands: `%1` for the first, `%2` for the second.

3. Remove the first trigger. Type:

    ```
    #UNTRIGGER {tells you}
    ```

4. Make the new trigger. Type:

    ```
    #TRIGGER {^(%w) tells you, '(*)'} {#COLOR bold,red;reply Thanks, %1}
    ```

    Read the pattern from the left. `^` means the line starts here. `(%w)` is one word, and it becomes `%1`. ` tells you, '` is plain text that must match. `(*)` is anything at all, and it becomes `%2`. The closing `'` must follow.

5. Type the `#SHOW` line again:

    ```
    #SHOW {Gandalf tells you, 'Have you seen my hat?'}
    ```

    The line turns red, and `reply Thanks, Gandalf` is sent to the MUD. Loopback Town does not know `reply` and answers `Huh?`, which is how you can tell it was sent. Try other names: `#SHOW {Mira tells you, 'Hello'}` sends `reply Thanks, Mira`.

### Look at it in the editor

6. Choose **View › Triggers**. The package editor opens on your triggers. Click the one whose pattern starts with `^(%w)`.

7. The **Script Text** tab shows your commands, with the pattern in the **Pattern** box above. The options panel at the bottom has the check boxes that decide when the trigger fires; leave them as they are.

    ![The trigger in the package editor](../images/shots/tut-first-trigger-editor.png){ .shot }
    *View › Triggers with the reply trigger selected: the Pattern box, the two commands in Script Text, and the options panel at the bottom.*

8. Click the **Test Pattern** tab. Type `Mira tells you, 'Hello'` into the sample text, then click **Test Trigger**. The tab says the trigger matches and lists `%1: Mira` and `%2: Hello`. This is the safest way to try a pattern, because nothing is sent and nothing needs to come from the MUD.

    ![Test Pattern showing the captures](../images/shots/tut-first-trigger-tester.png){ .shot }
    *The Test Pattern tab with the sample line typed in, the match confirmed, and %1 and %2 listed.*

## Check it works

- `#SHOW {Mira tells you, 'Hello'}` shows a red line and sends `reply Thanks, Mira`.
- `#SHOW {Mira shouts, 'Hello'}` stays the normal colour and sends nothing, because the line does not contain `tells you`.
- The trigger is in **View › Triggers**, and the Test Pattern tab agrees with what you saw.

If nothing happens, check the pattern for typing slips. The Test Pattern tab shows exactly which part of the sample fails to match.

## The finished trigger

```
#TRIGGER {^(%w) tells you, '(*)'} {#COLOR bold,red;reply Thanks, %1}
```

Real MUDs word their tells differently, so change the plain text to match yours. Pattern syntax is in the [scripting guide](../scripting/index.md).

## What next

- [A chat window](chat-window.md): send tells and channels to a window of their own.
- [Auto-heal](auto-heal.md): a trigger that reads your prompt and acts on a number.
- [[#GAG]] hides a line, [[#HIGHLIGHT]] is a shortcut for the colour trigger, and [[#UNTRIGGER]] removes one.
