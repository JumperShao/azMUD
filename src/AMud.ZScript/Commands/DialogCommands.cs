using AMud.Core.Scripting;
using AMud.ZScript.Runtime;

namespace AMud.ZScript.Commands;

/// <summary>Dialogs shown through <see cref="IClientUi"/>: #PROMPT, #PICK and #YESNO. The script waits for the answer.</summary>
internal static partial class CommandRegistrations
{
    private static void RegisterDialogs()
    {
        RegAsync("PROMPT", Prompt);
        RegAsync("PICK", Pick);
        RegAsync("YESNO", YesNo);
    }

    /// <summary>The UI for a dialog command, or null with a warning when the host has none.</summary>
    private static IClientUi? RequireUi(CommandContext c)
    {
        if (c.Ui is { } ui) return ui;
        c.Warn("needs a user interface (the host has no IClientUi)");
        return null;
    }

    /// <summary>#PROMPT var [caption] [echochar]: asks for the value of a variable (the current value is the default).</summary>
    private static async ValueTask<Flow> Prompt(CommandContext c)
    {
        if (RequireUi(c) is not { } ui) return Flow.Normal;
        var target = VarTarget(c, 0);
        if (target.Length == 0) return Flow.Normal;
        var current = ReadTarget(c, target).AsString();
        var caption = c.HasValue(1) ? c.Text(1) : $"Enter a value for {target}";
        var (answered, text) = await c.Engine.WaitForDialogAsync(ui.PromptAsync(caption, current, password: c.HasValue(2)));
        if (!answered) return Flow.AbortAll;
        if (text is not null) c.Interp.AssignTarget(target, text, c.Frame);
        return Flow.Normal;
    }

    /// <summary>
    /// #PICK item [item...]: shows a pick list and runs the commands of the selected items. A single string-list
    /// argument is split into items. <c>p:text</c> is the prompt, <c>o:1</c> single selection, <c>*item</c>
    /// pre-selected, <c>caption:command</c> shows the caption and runs the command.
    /// </summary>
    private static async ValueTask<Flow> Pick(CommandContext c)
    {
        if (RequireUi(c) is not { } ui) return Flow.Normal;
        var entries = new List<string>();
        for (var i = 0; i < c.Count; i++)
        {
            var value = c.TextValue(i);
            if (value.Kind == ZValueKind.List || c.Count == 1 && ZFormat.HasTopLevelSeparator(value.AsString()))
                entries.AddRange(value.AsList().Strings.Select(c.RenderText));
            else entries.Add(value.AsString());
        }
        var list = Dialogs.ParsePick(entries);
        if (list.Items.Count == 0) return Flow.Normal;
        var (answered, selected) = await c.Engine.WaitForDialogAsync(ui.PickAsync(list.Prompt, list.Items, multiple: !list.Single));
        if (!answered) return Flow.AbortAll;
        if (selected is null) return Flow.Normal;
        foreach (var index in selected)
        {
            if (index < 0 || index >= list.Items.Count) continue;
            var flow = await RunCommandText(c, list.Items[index].Value);
            if (flow == Flow.AbortAll) return flow;
        }
        return Flow.Normal;
    }

    /// <summary>
    /// #YESNO question [{commands}] [{commands}] ...: Yes runs the first block, No the second, Escape neither.
    /// <c>{Caption:commands}</c> defines custom buttons; <c>*</c> marks the default one.
    /// </summary>
    private static async ValueTask<Flow> YesNo(CommandContext c)
    {
        if (RequireUi(c) is not { } ui) return Flow.Normal;
        var question = c.Text(0);
        var (buttons, commands) = Dialogs.ParseButtons(Enumerable.Range(1, Math.Max(0, c.Count - 1)).Select(c.Stored).ToList());
        var (answered, pressed) = await c.Engine.WaitForDialogAsync(ui.YesNoAsync(question, buttons));
        if (!answered) return Flow.AbortAll;
        if (pressed is not { } index || index < 0 || index >= commands.Count) return Flow.Normal;
        return await RunCommandText(c, commands[index]);
    }

    private static async ValueTask<Flow> RunCommandText(CommandContext c, string commands)
    {
        if (commands.Trim().Length == 0) return Flow.Normal;
        var script = c.Engine.GetScript(commands);
        c.Engine.ReportDiagnostics(script, c.Frame.Source);
        var flow = await c.RunAsync(script.Root);
        return flow == Flow.AbortAll ? flow : Flow.Normal;
    }
}
