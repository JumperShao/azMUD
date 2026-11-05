using AzMud.Core.Scripting;

namespace AzMud.ZScript.Runtime;

/// <summary>A parsed pick list (#PICK, %pick): the prompt (<c>p:text</c>), single selection (<c>o:1</c>) and the items.</summary>
internal sealed record PickList(string? Prompt, bool Single, IReadOnlyList<PickItem> Items);

/// <summary>Argument parsing shared by the dialog commands (#PICK, #YESNO) and functions (%pick, %yesno).</summary>
internal static class Dialogs
{
    /// <summary>
    /// Splits <c>caption:command</c>. The text before the first <c>:</c> is a caption only when it does not look like
    /// script (no <c>#</c>, <c>;</c>, <c>@</c>, <c>%</c>, <c>$</c>, braces or quotes), so commands such as
    /// <c>#SAY 12:30</c> are kept whole.
    /// </summary>
    public static (string? Caption, string Value) SplitCaption(string entry)
    {
        var colon = entry.IndexOf(':');
        if (colon <= 0) return (null, entry);
        var caption = entry[..colon];
        if (caption.IndexOfAny(['#', ';', '@', '%', '$', '{', '}', '(', '"']) >= 0) return (null, entry);
        return (caption.Trim(), entry[(colon + 1)..]);
    }

    /// <summary>Parses pick-list entries: <c>p:prompt</c>, <c>o:1</c>, <c>*default</c> and <c>caption:value</c>.</summary>
    public static PickList ParsePick(IEnumerable<string> entries)
    {
        string? prompt = null;
        var single = false;
        var items = new List<PickItem>();
        foreach (var raw in entries)
        {
            var entry = raw.Trim();
            if (entry.Length == 0) continue;
            if (entry.StartsWith("p:", StringComparison.OrdinalIgnoreCase))
            {
                prompt = entry[2..].Trim();
                continue;
            }
            if (entry.StartsWith("o:", StringComparison.OrdinalIgnoreCase))
            {
                single = entry[2..].Trim() is not ("" or "0");
                continue;
            }
            var selected = entry.StartsWith('*');
            if (selected) entry = entry[1..];
            var (caption, value) = SplitCaption(entry);
            items.Add(new PickItem(caption ?? value, value, selected));
        }
        return new PickList(prompt, single, items);
    }

    /// <summary>
    /// Parses #YESNO / %yesno buttons (<c>Caption:command</c>, <c>*</c> = default). Buttons without a caption are
    /// called Yes and No (then their own text). The dialog has at least a Yes and a No button (a missing No does
    /// nothing). The first button is the default unless another is marked.
    /// </summary>
    public static (List<DialogButton> Buttons, List<string> Values) ParseButtons(IReadOnlyList<string> entries)
    {
        var buttons = new List<DialogButton>();
        var values = new List<string>();
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i].Trim();
            var isDefault = entry.StartsWith('*');
            if (isDefault) entry = entry[1..];
            var (caption, value) = SplitCaption(entry);
            caption ??= i switch
            {
                0 => "Yes",
                1 => "No",
                _ => value,
            };
            buttons.Add(new DialogButton(caption, isDefault));
            values.Add(value);
        }
        if (buttons.Count == 0)
        {
            buttons.Add(new DialogButton("Yes", true));
            values.Add("");
        }
        if (buttons.Count == 1)
        {
            // A single command is the Yes button; No does nothing.
            buttons.Add(new DialogButton("No"));
            values.Add("");
        }
        if (!buttons.Any(b => b.IsDefault)) buttons[0] = buttons[0] with { IsDefault = true };
        return (buttons, values);
    }

    /// <summary>Boxes a dialog task for <see cref="PendingDialogException"/>.</summary>
    public static async Task<object?> Box<T>(Task<T> task) => await task;
}
