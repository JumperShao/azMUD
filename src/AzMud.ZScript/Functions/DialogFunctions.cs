using AzMud.Core.Scripting;
using AzMud.ZScript.Runtime;

namespace AzMud.ZScript.Functions;

/// <summary>
/// Dialog functions (%prompt, %pick, %yesno) on top of <see cref="IClientUi"/>. Expression evaluation is synchronous
/// and must not block the script thread (the UI thread in the app): when the dialog is still open the function throws
/// <see cref="PendingDialogException"/>, the statement waits for the answer and runs again, and the function then
/// returns the answer (see <see cref="DialogReplay"/>).
/// </summary>
internal static partial class FunctionRegistrations
{
    private static void RegisterDialogs()
    {
        F("prompt", c => Dialog(c, "prompt",
            ui => ui.PromptAsync(c.Has(1) ? c.Text(1) : "Enter a value", c.Has(0) ? c.Text(0) : "", password: c.Has(2)),
            text => text ?? ""));
        F("pick", c =>
        {
            var entries = new List<string>();
            foreach (var value in c.ValuesFrom(0))
            {
                if (value.Kind == ZValueKind.List) entries.AddRange(value.AsList().Strings);
                else entries.Add(value.AsString());
            }
            var list = Dialogs.ParsePick(entries);
            return Dialog(c, "pick", ui => ui.PickAsync(list.Prompt, list.Items, multiple: !list.Single), selected =>
            {
                if (selected is null) return "";
                var values = selected.Where(i => i >= 0 && i < list.Items.Count).Select(i => ZValue.FromString(list.Items[i].Value)).ToList();
                return values.Count == 1 ? values[0] : ZValue.FromList(new ZList(values));
            });
        });
        F("yesno", c =>
        {
            // Without buttons cMUD shows Yes, No and Cancel ("%yesno("Do you really want to quit now?") shows Yes, No and
            // Cancel"); the result stays true/false, as #IF (%yesno(...)) uses it: Yes gives 1, No and Cancel 0.
            var standard = c.Count <= 1;
            List<DialogButton> buttons = standard
                ? [new DialogButton("Yes", IsDefault: true), new DialogButton("No"), new DialogButton("Cancel")]
                : Dialogs.ParseButtons(c.ValuesFrom(1).Select(v => v.AsString()).ToList()).Buttons;
            return Dialog(c, "yesno", ui => ui.YesNoAsync(c.Text(0), buttons), pressed =>
            {
                // Two buttons give 1 (the first) or 0; more buttons give the button number. Escape gives 0.
                if (pressed is not { } index || index < 0 || index >= buttons.Count) return 0;
                return buttons.Count <= 2 || standard ? (index == 0 ? 1 : 0) : index + 1;
            });
        });
    }

    /// <summary>Shows a dialog, or replays its answer when the statement runs again after waiting for it.</summary>
    private static ZValue Dialog<T>(FunctionContext c, string name, Func<IClientUi, Task<T>> show, Func<T?, ZValue> convert)
    {
        if (c.Engine.Host?.Ui is not { } ui)
        {
            c.Engine.WarnOnce("func:" + name, $"%{name} needs a user interface (the host has no IClientUi)");
            return ZValue.Null;
        }
        var replay = c.Frame.ActiveReplay();
        if (replay is not null && replay.Next < replay.Results.Count) return convert((T?)replay.Results[replay.Next++]);
        var task = show(ui);
        if (task.IsCompleted)
        {
            var result = task.IsCompletedSuccessfully ? task.Result : default;
            if (replay is not null)
            {
                replay.Results.Add(result);
                replay.Next++;
            }
            return convert(result);
        }
        if (replay is null)
        {
            c.Engine.WarnOnce("func-wait:" + name, $"%{name} cannot wait for the user here (only statements can wait for a dialog)");
            return convert(default);
        }
        throw new PendingDialogException(Dialogs.Box(task));
    }
}
